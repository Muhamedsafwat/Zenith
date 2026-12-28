#include "input/mouse/mouseinputbackend.h"

namespace zenith::mouse {

namespace {

class NullMouseInputBackend final : public MouseInputBackend {
  public:
    bool start() override {
        return false;
    }
    void stop() override {
    }
    std::vector<MouseDeviceInfo> refreshDevices() override {
        return {};
    }
    std::vector<MouseDeviceInfo> devices() const override {
        return {};
    }
    std::string lastError() const override {
        return "Per-device raw mouse input is not supported on this platform.";
    }
};

} // namespace

std::unique_ptr<MouseInputBackend> createMouseInputBackend() {
    return std::make_unique<NullMouseInputBackend>();
}

} // namespace zenith::mouse
