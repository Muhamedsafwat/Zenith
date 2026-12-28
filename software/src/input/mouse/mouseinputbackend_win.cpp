#include "input/mouse/mouseinputbackend.h"

// clang-format off
#include <windows.h>   // must be included before other Win32 headers
#include <initguid.h> // defines the DEVPKEY_* constants in this unit
#include <cfgmgr32.h>
#include <devpkey.h>
// clang-format on

#include <algorithm>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstdio>
#include <cwchar>
#include <mutex>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>

namespace zenith::mouse {

namespace {

constexpr wchar_t kWindowClassName[] = L"ZenithMouseInputMessageWindow";
constexpr UINT kMsgRefreshDevices = WM_APP + 1;
constexpr USHORT kHidUsagePageGenericDesktop = 0x01;
constexpr USHORT kHidUsageMouse = 0x02;
constexpr DWORD kRidevInputSink = 0x00000100;
constexpr DWORD kRidevDevNotify = 0x00002000;
constexpr USHORT kMouseMoveAbsolute = 0x0001;

int64_t timestampNs() {
    static const double kNsPerTick = []() {
        LARGE_INTEGER freq{};
        if (QueryPerformanceFrequency(&freq) && freq.QuadPart > 0) {
            return 1e9 / static_cast<double>(freq.QuadPart);
        }
        return 1e6;
    }();
    LARGE_INTEGER counter{};
    QueryPerformanceCounter(&counter);
    return static_cast<int64_t>(static_cast<double>(counter.QuadPart) * kNsPerTick);
}

std::string wideToUtf8(const std::wstring& text) {
    if (text.empty()) {
        return {};
    }
    const int size = WideCharToMultiByte(
            CP_UTF8, 0, text.data(), static_cast<int>(text.size()),
            nullptr, 0, nullptr, nullptr);
    if (size <= 0) {
        return {};
    }
    std::string result(static_cast<std::size_t>(size), '\0');
    WideCharToMultiByte(
            CP_UTF8, 0, text.data(), static_cast<int>(text.size()),
            result.data(), size, nullptr, nullptr);
    return result;
}

std::wstring devicePath(HANDLE handle) {
    UINT chars = 0;
    if (GetRawInputDeviceInfoW(handle, RIDI_DEVICENAME, nullptr, &chars) ==
            static_cast<UINT>(-1) ||
            chars == 0) {
        return {};
    }
    std::wstring buffer(chars, L'\0');
    const UINT copied = GetRawInputDeviceInfoW(
            handle, RIDI_DEVICENAME, buffer.data(), &chars);
    if (copied == static_cast<UINT>(-1)) {
        return {};
    }
    while (!buffer.empty() && buffer.back() == L'\0') {
        buffer.pop_back();
    }
    return buffer;
}

std::wstring deviceProperty(const std::wstring& path, const DEVPROPKEY& key) {
    if (path.empty()) {
        return {};
    }
    DEVPROPTYPE type = 0;
    ULONG size = 0;
    // Querying the size is reported as CR_BUFFER_SMALL
    const CONFIGRET sizeResult = CM_Get_Device_Interface_PropertyW(
            path.c_str(), &key, &type, nullptr, &size, 0);
    if ((sizeResult != CR_SUCCESS && sizeResult != CR_BUFFER_SMALL) ||
            type != DEVPROP_TYPE_STRING || size == 0 || size > 4096) {
        return {};
    }
    std::vector<BYTE> buffer(size, 0);
    if (CM_Get_Device_Interface_PropertyW(
                path.c_str(), &key, &type, buffer.data(), &size, 0) !=
            CR_SUCCESS) {
        return {};
    }
    // DEVPROP_TYPE_STRING is UTF-16LE, NUL-terminated.
    const std::size_t charCount = size / sizeof(wchar_t);
    std::wstring value(reinterpret_cast<const wchar_t*>(buffer.data()), charCount);
    const auto nul = value.find(L'\0');
    if (nul != std::wstring::npos) {
        value.resize(nul);
    }
    return value;
}

void parseUsbIds(const std::wstring& path, uint32_t& vendorId, uint32_t& productId) {
    const auto parseHexAfter = [&path](const wchar_t* marker) -> uint32_t {
        constexpr std::size_t kMarkerLength = 4;
        for (std::size_t i = 0; i + 2 * kMarkerLength <= path.size(); ++i) {
            if (_wcsnicmp(path.c_str() + i, marker, kMarkerLength) == 0) {
                return static_cast<uint32_t>(std::wcstoul(
                        path.substr(i + kMarkerLength, 4).c_str(), nullptr, 16));
            }
        }
        return 0;
    };
    vendorId = parseHexAfter(L"VID_");
    productId = parseHexAfter(L"PID_");
}

MouseDeviceInfo buildDevice(HANDLE handle) {
    MouseDeviceInfo info;
    const std::wstring path = devicePath(handle);
    info.path = wideToUtf8(path);
    info.id = info.path; // Stable across restarts on the same USB port.

    const std::wstring friendly = deviceProperty(path, DEVPKEY_Device_FriendlyName);
    const std::wstring description = deviceProperty(path, DEVPKEY_Device_DeviceDesc);
    const std::wstring manufacturer = deviceProperty(path, DEVPKEY_Device_Manufacturer);
    info.manufacturer = wideToUtf8(manufacturer);

    if (!friendly.empty()) {
        info.displayName = wideToUtf8(friendly);
    } else if (!description.empty()) {
        info.displayName = wideToUtf8(description);
    } else {
        info.displayName = info.id.empty()
                ? std::string("Unknown mouse")
                : info.id.substr(info.id.find_last_of('#') == std::string::npos
                                ? 0
                                : info.id.find_last_of('#') + 1);
    }

    RID_DEVICE_INFO rid{};
    rid.cbSize = sizeof(rid);
    UINT infoSize = sizeof(rid);
    const UINT result = GetRawInputDeviceInfoW(
            handle, RIDI_DEVICEINFO, &rid, &infoSize);
    if (result != static_cast<UINT>(-1) && rid.dwType == RIM_TYPEMOUSE) {
        info.buttonCount = rid.mouse.dwNumberOfButtons;
        info.sampleRate = rid.mouse.dwSampleRate;
    }
    parseUsbIds(path, info.vendorId, info.productId);
    if (info.vendorId != 0 || info.productId != 0) {
        char suffix[32];
        std::snprintf(suffix, sizeof(suffix), " (VID_%04X/PID_%04X)",
                info.vendorId, info.productId);
        if (info.displayName.find(suffix) == std::string::npos) {
            info.displayName += suffix;
        }
    }
    return info;
}

class Win32RawInputBackend final : public MouseInputBackend {
  public:
    ~Win32RawInputBackend() override {
        stop();
    }

    bool start() override {
        if (m_running.load()) {
            return true;
        }
        stop(); // Join the thread of a failed attempt
        m_ready = false;
        {
            const std::lock_guard lock(m_errorMutex);
            m_lastError.clear();
        }
        m_thread = std::thread([this]() { threadMain(); });
        {
            std::unique_lock lock(m_startMutex);
            m_startCv.wait(lock, [this]() { return m_ready; });
        }
        return m_running.load();
    }

    void stop() override {
        if (!m_thread.joinable()) {
            return;
        }
        HWND hwnd = m_hwnd.load();
        if (hwnd != nullptr) {
            PostMessageW(hwnd, WM_CLOSE, 0, 0);
        }
        m_thread.join();
    }

    std::vector<MouseDeviceInfo> refreshDevices() override {
        std::vector<MouseDeviceInfo> devices;
        UINT count = 0;
        UINT listSize = sizeof(RAWINPUTDEVICELIST);
        if (GetRawInputDeviceList(nullptr, &count, listSize) ==
                static_cast<UINT>(-1) ||
                count == 0) {
            publishDevices(devices);
            return devices;
        }
        std::vector<RAWINPUTDEVICELIST> list(count);
        const UINT copied = GetRawInputDeviceList(list.data(), &count, listSize);
        if (copied == static_cast<UINT>(-1)) {
            reportError("GetRawInputDeviceList failed.");
            publishDevices(devices);
            return devices;
        }

        std::unordered_map<HANDLE, MouseDeviceInfo> byHandle;
        for (UINT i = 0; i < copied; ++i) {
            if (list[i].dwType != RIM_TYPEMOUSE) {
                continue;
            }
            MouseDeviceInfo info = buildDevice(list[i].hDevice);
            if (info.id.empty()) {
                continue;
            }
            byHandle[list[i].hDevice] = info;
            devices.push_back(info);
        }
        std::sort(devices.begin(), devices.end(),
                [](const MouseDeviceInfo& a, const MouseDeviceInfo& b) {
                    if (a.displayName != b.displayName) {
                        return a.displayName < b.displayName;
                    }
                    return a.id < b.id;
                });
        {
            std::lock_guard lock(m_devicesMutex);
            m_devicesByHandle = byHandle;
        }
        publishDevices(devices);
        return devices;
    }

    std::vector<MouseDeviceInfo> devices() const override {
        std::lock_guard lock(m_devicesMutex);
        std::vector<MouseDeviceInfo> result;
        result.reserve(m_devicesByHandle.size());
        for (const auto& [handle, info] : m_devicesByHandle) {
            (void)handle;
            result.push_back(info);
        }
        std::sort(result.begin(), result.end(),
                [](const MouseDeviceInfo& a, const MouseDeviceInfo& b) {
                    return a.displayName < b.displayName;
                });
        return result;
    }

    std::string lastError() const override {
        std::lock_guard lock(m_errorMutex);
        return m_lastError;
    }

  private:
    static LRESULT CALLBACK wndProc(
            HWND hwnd, UINT message, WPARAM wParam, LPARAM lParam) {
        auto* self = reinterpret_cast<Win32RawInputBackend*>(
                GetWindowLongPtrW(hwnd, GWLP_USERDATA));
        if (self != nullptr) {
            if (message == WM_INPUT) {
                self->processRawInput(reinterpret_cast<HRAWINPUT>(lParam));
                return DefWindowProcW(hwnd, message, wParam, lParam);
            }
            if (message == WM_INPUT_DEVICE_CHANGE ||
                    message == kMsgRefreshDevices) {
                self->refreshDevices();
                return 0;
            }
            if (message == WM_CLOSE) {
                DestroyWindow(hwnd);
                return 0;
            }
            if (message == WM_DESTROY) {
                PostQuitMessage(0);
                return 0;
            }
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    void threadMain() {
        HINSTANCE instance = GetModuleHandleW(nullptr);
        WNDCLASSEXW wc{};
        wc.cbSize = sizeof(wc);
        wc.lpfnWndProc = &Win32RawInputBackend::wndProc;
        wc.hInstance = instance;
        wc.lpszClassName = kWindowClassName;

        if (RegisterClassExW(&wc) == 0) {
            reportError("RegisterClassExW failed for ZENITH raw input window.");
            signalReady();
            return;
        }

        HWND hwnd = CreateWindowExW(0, kWindowClassName, L"ZENITH Mouse Input",
                0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, instance, nullptr);
        if (hwnd == nullptr) {
            reportError("CreateWindowExW failed for ZENITH raw input window.");
            UnregisterClassW(kWindowClassName, instance);
            signalReady();
            return;
        }
        m_hwnd.store(hwnd);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA,
                reinterpret_cast<LONG_PTR>(this));

        RAWINPUTDEVICE device{};
        device.usUsagePage = kHidUsagePageGenericDesktop;
        device.usUsage = kHidUsageMouse;
        device.dwFlags = kRidevInputSink | kRidevDevNotify;
        device.hwndTarget = hwnd;
        if (!RegisterRawInputDevices(&device, 1, sizeof(device))) {
            reportError("RegisterRawInputDevices failed for mouse devices.");
            m_hwnd.store(nullptr);
            DestroyWindow(hwnd);
            UnregisterClassW(kWindowClassName, instance);
            signalReady();
            return;
        }

        m_running.store(true);
        refreshDevices();
        signalReady();

        MSG msg{};
        int status = 0;
        while ((status = GetMessageW(&msg, nullptr, 0, 0)) > 0) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
        if (status < 0) {
            reportError("GetMessageW failed in raw input thread.");
        }

        m_running.store(false);
        m_hwnd.store(nullptr);
        if (hwnd != nullptr && IsWindow(hwnd)) {
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, 0);
            DestroyWindow(hwnd);
        }
        UnregisterClassW(kWindowClassName, instance);
    }

    void signalReady() {
        {
            std::lock_guard lock(m_startMutex);
            m_ready = true;
        }
        m_startCv.notify_all();
    }

    void processRawInput(HRAWINPUT rawHandle) {
        UINT size = 0;
        const UINT headerSize = sizeof(RAWINPUTHEADER);
        if (GetRawInputData(rawHandle, RID_INPUT, nullptr, &size, headerSize) ==
                static_cast<UINT>(-1) ||
                size <= headerSize || size > 65536) {
            return;
        }
        std::vector<BYTE> buffer(size);
        const UINT copied = GetRawInputData(
                rawHandle, RID_INPUT, buffer.data(), &size, headerSize);
        if (copied == static_cast<UINT>(-1) || copied < headerSize + sizeof(RAWMOUSE)) {
            return;
        }

        const auto* header = reinterpret_cast<const RAWINPUTHEADER*>(buffer.data());
        if (header->dwType != RIM_TYPEMOUSE) {
            return;
        }
        const auto* mouse = reinterpret_cast<const RAWMOUSE*>(buffer.data() + headerSize);
        if (mouse->usFlags & kMouseMoveAbsolute) {
            // Absolute pointing devices (touch screens, tablets) do not emit
            // the relative movement reports needed for wheel calibration.
            return;
        }
        if (mouse->lLastX == 0 && mouse->lLastY == 0 &&
                (mouse->usButtonFlags & (RI_MOUSE_LEFT_BUTTON_DOWN |
                        RI_MOUSE_LEFT_BUTTON_UP)) == 0) {
            return;
        }

        MouseDeviceInfo device;
        bool found = false;
        {
            std::lock_guard lock(m_devicesMutex);
            const auto it = m_devicesByHandle.find(header->hDevice);
            if (it != m_devicesByHandle.end()) {
                device = it->second;
                found = true;
            }
        }
        if (!found) {
            device = buildDevice(header->hDevice);
            if (device.id.empty()) {
                return; // Input injected by software
            }
            std::lock_guard lock(m_devicesMutex);
            m_devicesByHandle[header->hDevice] = device;
        }

        uint16_t buttons = 0;
        if (mouse->usButtonFlags & RI_MOUSE_LEFT_BUTTON_DOWN) {
            buttons |= kButtonLeftDown;
        }
        if (mouse->usButtonFlags & RI_MOUSE_LEFT_BUTTON_UP) {
            buttons |= kButtonLeftUp;
        }
        emitInput(RawMouseEvent{
                device.id,
                static_cast<int32_t>(mouse->lLastX),
                static_cast<int32_t>(mouse->lLastY),
                buttons,
                timestampNs()});
    }

    void publishDevices(const std::vector<MouseDeviceInfo>& devices) {
        emitDevices(devices);
    }

    void reportError(const std::string& message) {
        {
            std::lock_guard lock(m_errorMutex);
            m_lastError = message;
        }
        emitError(message);
    }

    std::thread m_thread;
    std::atomic<HWND> m_hwnd{nullptr};
    std::atomic<bool> m_running{false};
    bool m_ready = false;
    std::mutex m_startMutex;
    std::condition_variable m_startCv;
    mutable std::mutex m_devicesMutex;
    std::unordered_map<HANDLE, MouseDeviceInfo> m_devicesByHandle;
    mutable std::mutex m_errorMutex;
    std::string m_lastError;
};

} // namespace

std::unique_ptr<MouseInputBackend> createMouseInputBackend() {
    return std::make_unique<Win32RawInputBackend>();
}

} // namespace zenith::mouse
