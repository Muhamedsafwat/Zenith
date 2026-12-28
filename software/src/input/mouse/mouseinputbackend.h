#pragma once

#include <functional>
#include <memory>
#include <string>
#include <vector>

#include "input/mouse/mousejogtypes.h"

namespace zenith::mouse {

/// Cross-platform interface for per-device relative mouse capture.
/// Callbacks are invoked on the backend's own input thread; consumers must
/// never touch Qt widgets or Mixxx engine objects directly from them.
class MouseInputBackend {
  public:
    using InputCallback = std::function<void(const RawMouseEvent&)>;
    using DevicesCallback = std::function<void(const std::vector<MouseDeviceInfo>&)>;
    using ErrorCallback = std::function<void(const std::string&)>;

    virtual ~MouseInputBackend() = default;

    virtual bool start() = 0;
    virtual void stop() = 0;
    virtual std::vector<MouseDeviceInfo> refreshDevices() = 0;
    virtual std::vector<MouseDeviceInfo> devices() const = 0;
    virtual std::string lastError() const = 0;

    void setInputCallback(InputCallback callback) {
        m_inputCallback = std::move(callback);
    }
    void setDevicesCallback(DevicesCallback callback) {
        m_devicesCallback = std::move(callback);
    }
    void setErrorCallback(ErrorCallback callback) {
        m_errorCallback = std::move(callback);
    }

  protected:
    void emitInput(const RawMouseEvent& event) const {
        if (m_inputCallback) {
            m_inputCallback(event);
        }
    }
    void emitDevices(const std::vector<MouseDeviceInfo>& devices) const {
        if (m_devicesCallback) {
            m_devicesCallback(devices);
        }
    }
    void emitError(const std::string& message) const {
        if (m_errorCallback) {
            m_errorCallback(message);
        }
    }

  private:
    InputCallback m_inputCallback;
    DevicesCallback m_devicesCallback;
    ErrorCallback m_errorCallback;
};

/// Factory implemented per platform in mouseinputbackend_{win,mac,none}.cpp.
std::unique_ptr<MouseInputBackend> createMouseInputBackend();

} // namespace zenith::mouse
