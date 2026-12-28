#pragma once

#include <cstdint>
#include <string>

#include "input/mouse/mousejogtypes.h"

namespace zenith::mouse {

/// Measures raw relative counts for a known physical rotation angle and
/// derives counts/revolution. Never uses cursor pixels or OS pointer
/// acceleration. Pure C++ so calibration math is directly unit-testable.
class MouseCalibration {
  public:
    MouseCalibration(std::string deviceId,
            MouseAxis axis,
            double angleDegrees,
            double referenceCountsPerRevolution);

    void start();
    void stop();
    void reset();
    void addDelta(int dx, int dy);

    [[nodiscard]] CalibrationSnapshot snapshot() const;
    [[nodiscard]] CalibrationResult finish();

    [[nodiscard]] const std::string& deviceId() const {
        return m_deviceId;
    }

  private:
    std::string m_deviceId;
    MouseAxis m_axis;
    double m_angleDegrees;
    double m_referenceCpr;
    bool m_active = false;
    double m_totalAbsolute = 0.0;
    double m_signed = 0.0;
    int64_t m_eventCount = 0;
    int m_lastAxisValue = 0;
    int64_t m_startedTimestampNs = 0;
    int64_t m_lastTimestampNs = 0;

    [[nodiscard]] double elapsedSeconds() const;
};

} // namespace zenith::mouse
