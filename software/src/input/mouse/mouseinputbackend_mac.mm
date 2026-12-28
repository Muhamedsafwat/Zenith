#include "input/mouse/mouseinputbackend.h"

#include <CoreFoundation/CoreFoundation.h>
#include <IOKit/hid/IOHIDDevice.h>
#include <IOKit/hid/IOHIDElement.h>
#include <IOKit/hid/IOHIDKeys.h>
#include <IOKit/hid/IOHIDManager.h>
#include <IOKit/hid/IOHIDUsageTables.h>
#include <IOKit/hid/IOHIDValue.h>
#include <IOKit/hidsystem/IOHIDLib.h>

#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstdio>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <utility>
#include <vector>

namespace zenith::mouse {

namespace {

int64_t timestampNs() {
    return std::chrono::duration_cast<std::chrono::nanoseconds>(
            std::chrono::steady_clock::now().time_since_epoch())
            .count();
}

std::string cfStringToUtf8(CFStringRef string) {
    if (string == nullptr) {
        return {};
    }
    const CFIndex maxSize = CFStringGetMaximumSizeForEncoding(
            CFStringGetLength(string), kCFStringEncodingUTF8) + 1;
    std::vector<char> buffer(static_cast<std::size_t>(maxSize), '\0');
    if (!CFStringGetCString(string, buffer.data(), maxSize, kCFStringEncodingUTF8)) {
        return {};
    }
    return std::string(buffer.data());
}

std::string deviceStringProperty(IOHIDDeviceRef device, CFStringRef key) {
    CFTypeRef value = IOHIDDeviceGetProperty(device, key);
    if (value == nullptr || CFGetTypeID(value) != CFStringGetTypeID()) {
        return {};
    }
    return cfStringToUtf8(static_cast<CFStringRef>(value));
}

uint32_t deviceNumberProperty(IOHIDDeviceRef device, CFStringRef key) {
    CFTypeRef value = IOHIDDeviceGetProperty(device, key);
    if (value == nullptr || CFGetTypeID(value) != CFNumberGetTypeID()) {
        return 0;
    }
    uint32_t number = 0;
    if (!CFNumberGetValue(static_cast<CFNumberRef>(value), kCFNumberSInt32Type, &number)) {
        return 0;
    }
    return number;
}

MouseDeviceInfo buildDevice(IOHIDDeviceRef device) {
    MouseDeviceInfo info;
    const uint32_t vendorId = deviceNumberProperty(device, CFSTR("VendorID"));
    const uint32_t productId = deviceNumberProperty(device, CFSTR("ProductID"));
    const uint32_t locationId = deviceNumberProperty(device, CFSTR("LocationID"));
    const std::string serial = deviceStringProperty(device, CFSTR("SerialNumber"));

    info.vendorId = vendorId;
    info.productId = productId;
    info.manufacturer = deviceStringProperty(device, CFSTR("Manufacturer"));
    const std::string product = deviceStringProperty(device, CFSTR("Product"));
    info.displayName = product.empty() ? std::string("Unknown mouse") : product;
    if (!info.manufacturer.empty() &&
            info.displayName.find(info.manufacturer) == std::string::npos) {
        info.displayName = info.manufacturer + " " + info.displayName;
    }

    // Stable identity for the same physical device on the same USB/BT port.
    // Neither IOHIDDeviceRef nor the "UniqueID" property may be part of this,
    // both change when the device is reconnected.
    char idBuffer[256];
    std::snprintf(idBuffer, sizeof(idBuffer), "mac:%04X:%04X:%08X:%s",
            vendorId, productId, locationId, serial.c_str());
    info.id = idBuffer;
    info.path = info.id;

    CFArrayRef elements = IOHIDDeviceCopyMatchingElements(device, nullptr, 0);
    if (elements != nullptr) {
        const CFIndex count = CFArrayGetCount(elements);
        uint32_t buttons = 0;
        bool hasRelativeAxis = false;
        for (CFIndex i = 0; i < count; ++i) {
            auto element = static_cast<IOHIDElementRef>(
                    const_cast<void*>(CFArrayGetValueAtIndex(elements, i)));
            const uint32_t page = IOHIDElementGetUsagePage(element);
            const uint32_t usage = IOHIDElementGetUsage(element);
            if (page == kHIDPage_GenericDesktop &&
                    (usage == kHIDUsage_GD_X || usage == kHIDUsage_GD_Y) &&
                    IOHIDElementIsRelative(element)) {
                hasRelativeAxis = true;
            } else if (page == kHIDPage_Button && !IOHIDElementIsArray(element) &&
                    usage >= 1 && usage <= 32) {
                buttons++;
            }
        }
        CFRelease(elements);
        info.buttonCount = buttons;
        if (!hasRelativeAxis) {
            info.id.clear(); // Absolute-only pointing device; excluded downstream.
        }
    }
    return info;
}

class MacHidMouseBackend final : public MouseInputBackend {
  public:
    ~MacHidMouseBackend() override {
        stop();
    }

    bool start() override {
        if (m_running.load()) {
            return true;
        }
        stop(); // Join the thread of a failed attempt
        m_stopRequested.store(false);
        m_ready = false;
        {
            const std::lock_guard lock(m_errorMutex);
            m_lastError.clear();
        }
        m_thread = std::thread([this]() { threadMain(); });
        std::unique_lock lock(m_startMutex);
        m_startCv.wait(lock, [this]() { return m_ready; });
        return m_running.load();
    }

    void stop() override {
        if (!m_thread.joinable()) {
            return;
        }
        m_stopRequested.store(true);
        {
            const std::lock_guard lock(m_runLoopMutex);
            if (m_runLoop != nullptr) {
                CFRunLoopStop(m_runLoop);
            }
        }
        m_thread.join();
    }

    /// The device map is kept up to date by the HID manager's callbacks
    std::vector<MouseDeviceInfo> refreshDevices() override {
        return devices();
    }

    std::vector<MouseDeviceInfo> devices() const override {
        std::lock_guard lock(m_devicesMutex);
        std::vector<MouseDeviceInfo> result;
        result.reserve(m_devicesById.size());
        for (const auto& [device, info] : m_devicesById) {
            (void)device;
            result.push_back(info);
        }
        sortDevices(result);
        // One physical mouse may expose several HID interfaces
        result.erase(std::unique(result.begin(),
                             result.end(),
                             [](const MouseDeviceInfo& a, const MouseDeviceInfo& b) {
                                 return a.id == b.id;
                             }),
                result.end());
        return result;
    }

    std::string lastError() const override {
        std::lock_guard lock(m_errorMutex);
        return m_lastError;
    }

  private:
    static void sortDevices(std::vector<MouseDeviceInfo>& devices) {
        std::sort(devices.begin(), devices.end(),
                [](const MouseDeviceInfo& a, const MouseDeviceInfo& b) {
                    if (a.displayName != b.displayName) {
                        return a.displayName < b.displayName;
                    }
                    return a.id < b.id;
                });
    }

    static void deviceMatchingCallback(
            void* context, IOReturn status, void*, IOHIDDeviceRef device) {
        auto* self = static_cast<MacHidMouseBackend*>(context);
        if (status != kIOReturnSuccess || device == nullptr) {
            return;
        }
        const MouseDeviceInfo info = buildDevice(device);
        if (info.id.empty()) {
            return;
        }
        {
            const std::lock_guard lock(self->m_devicesMutex);
            self->m_devicesById[device] = info;
        }
        self->emitDevices(self->devices());
    }

    static void deviceRemovalCallback(
            void* context, IOReturn, void*, IOHIDDeviceRef device) {
        auto* self = static_cast<MacHidMouseBackend*>(context);
        self->flushReport();
        {
            const std::lock_guard lock(self->m_devicesMutex);
            self->m_devicesById.erase(device);
        }
        self->emitDevices(self->devices());
    }

    /// Called for each changed element, i.e. X, Y and buttons of the same
    /// report arrive separately, but with identical timestamps.
    static void inputValueCallback(
            void* context, IOReturn status, void*, IOHIDValueRef value) {
        auto* self = static_cast<MacHidMouseBackend*>(context);
        if (status != kIOReturnSuccess || value == nullptr) {
            return;
        }
        IOHIDElementRef element = IOHIDValueGetElement(value);
        const uint32_t page = IOHIDElementGetUsagePage(element);
        const uint32_t usage = IOHIDElementGetUsage(element);
        const bool isAxis = page == kHIDPage_GenericDesktop &&
                (usage == kHIDUsage_GD_X || usage == kHIDUsage_GD_Y) &&
                IOHIDElementIsRelative(element);
        const bool isPrimaryButton = page == kHIDPage_Button &&
                usage == kHIDUsage_Button_1 && !IOHIDElementIsArray(element);
        if (!isAxis && !isPrimaryButton) {
            return;
        }
        // Guard against vendor specific elements with oversized values
        if (IOHIDValueGetLength(value) > static_cast<CFIndex>(sizeof(CFIndex))) {
            return;
        }
        const auto intValue = static_cast<int32_t>(IOHIDValueGetIntegerValue(value));

        IOHIDDeviceRef device = IOHIDElementGetDevice(element);
        const uint64_t hidTimestamp = IOHIDValueGetTimeStamp(value);
        if (device != self->m_reportDevice ||
                hidTimestamp != self->m_reportHidTimestamp) {
            self->flushReport();
            self->m_reportDevice = device;
            self->m_reportHidTimestamp = hidTimestamp;
        }
        if (isPrimaryButton) {
            self->m_report.buttonFlags |=
                    intValue != 0 ? kButtonLeftDown : kButtonLeftUp;
        } else if (usage == kHIDUsage_GD_X) {
            self->m_report.dx += intValue;
        } else {
            self->m_report.dy += intValue;
        }
    }

    /// Emits the values collected from one report as a single event
    void flushReport() {
        RawMouseEvent report = std::move(m_report);
        m_report = {};
        IOHIDDeviceRef device = std::exchange(m_reportDevice, nullptr);
        if (device == nullptr ||
                (report.dx == 0 && report.dy == 0 && report.buttonFlags == 0)) {
            return;
        }
        {
            const std::lock_guard lock(m_devicesMutex);
            const auto it = m_devicesById.find(device);
            if (it == m_devicesById.end()) {
                return;
            }
            report.deviceId = it->second.id;
        }
        report.timestampNs = timestampNs();
        emitInput(report);
    }

    void threadMain() {
        {
            const std::lock_guard lock(m_runLoopMutex);
            m_runLoop = CFRunLoopGetCurrent();
        }
        IOHIDManagerRef manager = openManager();
        if (manager != nullptr) {
            m_running.store(true);
        }
        signalReady();

        if (manager != nullptr) {
            while (!m_stopRequested.load()) {
                // Returns after each handled source, so that a report is
                // complete and must not wait for the next one.
                CFRunLoopRunInMode(kCFRunLoopDefaultMode, 0.25, TRUE);
                flushReport();
            }
            m_running.store(false);
            closeManager(manager);
            const std::lock_guard lock(m_devicesMutex);
            m_devicesById.clear();
        }

        // The run loop is deallocated with this thread
        const std::lock_guard lock(m_runLoopMutex);
        m_runLoop = nullptr;
    }

    IOHIDManagerRef openManager() {
        IOHIDManagerRef manager = IOHIDManagerCreate(
                kCFAllocatorDefault, kIOHIDManagerOptionNone);
        if (manager == nullptr) {
            reportError("IOHIDManagerCreate failed.");
            return nullptr;
        }

        // Filter to GenericDesktop/Mouse devices only, before opening the
        // manager so non-mouse HID devices are never opened.
        const int32_t usagePageValue = kHIDPage_GenericDesktop;
        const int32_t usageValue = kHIDUsage_GD_Mouse;
        CFNumberRef usagePage = CFNumberCreate(
                kCFAllocatorDefault, kCFNumberSInt32Type, &usagePageValue);
        CFNumberRef usage = CFNumberCreate(
                kCFAllocatorDefault, kCFNumberSInt32Type, &usageValue);
        const void* keys[] = {
                CFSTR(kIOHIDDeviceUsagePageKey), CFSTR(kIOHIDDeviceUsageKey)};
        const void* values[] = {usagePage, usage};
        CFDictionaryRef matching = CFDictionaryCreate(kCFAllocatorDefault,
                keys,
                values,
                2,
                &kCFTypeDictionaryKeyCallBacks,
                &kCFTypeDictionaryValueCallBacks);
        IOHIDManagerSetDeviceMatching(manager, matching);
        CFRelease(matching);
        CFRelease(usagePage);
        CFRelease(usage);

        IOHIDManagerRegisterDeviceMatchingCallback(
                manager, &MacHidMouseBackend::deviceMatchingCallback, this);
        IOHIDManagerRegisterDeviceRemovalCallback(
                manager, &MacHidMouseBackend::deviceRemovalCallback, this);
        IOHIDManagerRegisterInputValueCallback(
                manager, &MacHidMouseBackend::inputValueCallback, this);
        IOHIDManagerScheduleWithRunLoop(
                manager, CFRunLoopGetCurrent(), kCFRunLoopDefaultMode);

        // Shows the system prompt once and lists the app in the settings, where
        // the user can grant the permission.
        if (IOHIDCheckAccess(kIOHIDRequestTypeListenEvent) !=
                kIOHIDAccessTypeGranted) {
            IOHIDRequestAccess(kIOHIDRequestTypeListenEvent);
        }

        // Non-exclusive open: normal macOS cursor behavior stays intact.
        const IOReturn status = IOHIDManagerOpen(manager, kIOHIDOptionsTypeNone);
        if (status == kIOReturnSuccess) {
            return manager;
        }
        if (status == kIOReturnNotPermitted || status == kIOReturnNotPrivileged) {
            reportError(
                    "macOS Input Monitoring permission is required. Enable this "
                    "application under System Settings > Privacy & Security > "
                    "Input Monitoring, then restart it.");
        } else {
            reportError("IOHIDManagerOpen failed (status " +
                    std::to_string(status) + ").");
        }
        closeManager(manager);
        return nullptr;
    }

    static void closeManager(IOHIDManagerRef manager) {
        IOHIDManagerRegisterInputValueCallback(manager, nullptr, nullptr);
        IOHIDManagerRegisterDeviceMatchingCallback(manager, nullptr, nullptr);
        IOHIDManagerRegisterDeviceRemovalCallback(manager, nullptr, nullptr);
        IOHIDManagerUnscheduleFromRunLoop(
                manager, CFRunLoopGetCurrent(), kCFRunLoopDefaultMode);
        IOHIDManagerClose(manager, kIOHIDOptionsTypeNone);
        CFRelease(manager);
    }

    void signalReady() {
        {
            std::lock_guard lock(m_startMutex);
            m_ready = true;
        }
        m_startCv.notify_all();
    }

    void reportError(const std::string& message) {
        {
            std::lock_guard lock(m_errorMutex);
            m_lastError = message;
        }
        emitError(message);
    }

    std::thread m_thread;
    std::mutex m_runLoopMutex;
    CFRunLoopRef m_runLoop = nullptr;
    std::atomic<bool> m_running{false};
    std::atomic<bool> m_stopRequested{false};
    bool m_ready = false;

    // Report being assembled, only used on the input thread
    RawMouseEvent m_report;
    IOHIDDeviceRef m_reportDevice = nullptr;
    uint64_t m_reportHidTimestamp = 0;

    std::mutex m_startMutex;
    std::condition_variable m_startCv;
    mutable std::mutex m_devicesMutex;
    std::unordered_map<IOHIDDeviceRef, MouseDeviceInfo> m_devicesById;
    mutable std::mutex m_errorMutex;
    std::string m_lastError;
};

} // namespace

std::unique_ptr<MouseInputBackend> createMouseInputBackend() {
    return std::make_unique<MacHidMouseBackend>();
}

} // namespace zenith::mouse
