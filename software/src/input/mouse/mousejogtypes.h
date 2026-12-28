#pragma once

#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <string>
#include <vector>

namespace zenith::mouse {

enum class MouseAxis {
    X,
    Y,
    Combined
};

enum class ResponseCurve {
    Linear,
    Soft,
    Sharp
};

// Reported by platform backends. Button flags are the physical buttons of the
// device that produced the movement, so a held mouse button can optionally act
// as the momentary jog touch input.
constexpr uint16_t kButtonLeftDown = 0x0001;
constexpr uint16_t kButtonLeftUp = 0x0002;

struct RawMouseEvent {
    std::string deviceId;
    int32_t dx = 0;
    int32_t dy = 0;
    uint16_t buttonFlags = 0;
    int64_t timestampNs = 0;
};

struct MouseDeviceInfo {
    std::string id;
    std::string displayName;
    std::string path;
    std::string manufacturer;
    uint32_t vendorId = 0;
    uint32_t productId = 0;
    uint32_t buttonCount = 0;
    uint32_t sampleRate = 0;
};

// Persisted per-deck configuration. Physical calibration (countsPerRevolution)
// is deliberately independent of sensitivity and response shaping.
struct MouseJogConfig {
    bool enabled = false;
    std::string deviceId;
    MouseAxis axis = MouseAxis::X;
    bool invertDirection = false;
    double countsPerRevolution = 3600.0;
    bool calibrated = false;
    double calibrationAngle = 360.0;
    double sensitivity = 1.0;
    double outputGain = 1.0;
    int deadZoneCounts = 0;
    double smoothing = 0.0;
    double acceleration = 0.0;
    ResponseCurve curve = ResponseCurve::Linear;
    bool mouseButtonTouch = false;
};

struct JogProcessResult {
    bool accepted = false;
    int rawCounts = 0;
    double smoothedCounts = 0.0;
    double rotationDegrees = 0.0;
    // Signed degrees after curve, acceleration, invert, sensitivity and gain.
    double outputUnits = 0.0;
    double instantaneousRpm = 0.0;
};

struct CalibrationSnapshot {
    bool active = false;
    std::string deviceId;
    MouseAxis axis = MouseAxis::X;
    double angleDegrees = 0.0;
    double totalAbsoluteCounts = 0.0;
    double signedCounts = 0.0;
    int64_t eventCount = 0;
    double estimatedCountsPerRevolution = 0.0;
    double referenceCountsPerRevolution = 0.0;
    double progressFraction = 0.0;
    double durationSeconds = 0.0;
    int lastAxisValue = 0;
};

struct CalibrationResult {
    bool valid = false;
    double countsPerRevolution = 0.0;
    double totalAbsoluteCounts = 0.0;
    double signedCounts = 0.0;
    double angleDegrees = 0.0;
    int64_t eventCount = 0;
    double durationSeconds = 0.0;
    std::vector<std::string> warnings;
    std::vector<std::string> errors;
};

inline int selectAxisValue(int dx, int dy, MouseAxis axis) {
    switch (axis) {
    case MouseAxis::X:
        return dx;
    case MouseAxis::Y:
        return dy;
    case MouseAxis::Combined: {
        if (dx == 0 && dy == 0) {
            return 0;
        }
        const double magnitude = std::sqrt(
                static_cast<double>(dx) * dx + static_cast<double>(dy) * dy);
        const int signSource = std::abs(dx) >= std::abs(dy) ? dx : dy;
        int rounded = static_cast<int>(std::round(magnitude));
        if (rounded == 0) {
            rounded = 1;
        }
        return signSource < 0 ? -rounded : rounded;
    }
    }
    return dx;
}

inline double clampDouble(double value, double minValue, double maxValue) {
    if (value < minValue) {
        return minValue;
    }
    if (value > maxValue) {
        return maxValue;
    }
    return value;
}

inline double effectiveCountsPerRevolution(const MouseJogConfig& config) {
    return config.countsPerRevolution > 0.0 ? config.countsPerRevolution : 1.0;
}

} // namespace zenith::mouse
