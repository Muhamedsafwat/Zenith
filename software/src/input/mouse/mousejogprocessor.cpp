#include "input/mouse/mousejogprocessor.h"

#include <algorithm>

namespace zenith::mouse {

MouseJogProcessor::MouseJogProcessor()
        : MouseJogProcessor(MouseJogConfig{}) {
}

MouseJogProcessor::MouseJogProcessor(const MouseJogConfig& config)
        : m_config(config) {
}

void MouseJogProcessor::setConfig(const MouseJogConfig& config) {
    m_config = config;
}

void MouseJogProcessor::reset() {
    m_smoothedCounts = 0.0;
    m_deadZoneCarry = 0.0;
    m_lastTimestampNs = 0;
    m_hasTimestamp = false;
}

JogProcessResult MouseJogProcessor::process(
        int dx, int dy, int64_t timestampNs) {
    int raw = selectAxisValue(dx, dy, m_config.axis);
    if (raw == 0) {
        return {};
    }

    // A dead zone suppresses jitter, not slow playing. Sub-threshold reports
    // are carried until they become meaningful movement.
    const int deadZone = std::max(0, m_config.deadZoneCounts);
    if (deadZone > 0) {
        if (m_deadZoneCarry != 0.0 &&
                ((raw > 0) != (m_deadZoneCarry > 0))) {
            m_deadZoneCarry = 0.0;
        }
        m_deadZoneCarry += raw;
        if (std::abs(m_deadZoneCarry) < deadZone) {
            return {};
        }
        const int whole = static_cast<int>(std::trunc(m_deadZoneCarry));
        raw = whole;
        m_deadZoneCarry -= whole;
    }

    const double smoothing = clampDouble(m_config.smoothing, 0.0, 0.95);
    const double smoothed = smoothing <= 0.0
            ? static_cast<double>(raw)
            : m_smoothedCounts * smoothing + static_cast<double>(raw) * (1.0 - smoothing);
    m_smoothedCounts = smoothed;

    double elapsedSeconds = 0.0;
    if (m_hasTimestamp && timestampNs > m_lastTimestampNs) {
        elapsedSeconds = static_cast<double>(timestampNs - m_lastTimestampNs) / 1e9;
    }
    m_lastTimestampNs = timestampNs;
    m_hasTimestamp = true;

    const double cpr = effectiveCountsPerRevolution(m_config);
    const double rotationDegrees = smoothed / cpr * 360.0;

    double rpm = 0.0;
    if (elapsedSeconds > 0.000001) {
        rpm = std::abs(smoothed) / elapsedSeconds / cpr * 60.0;
    }

    const double degreesPerReport = std::abs(rotationDegrees);
    double curveFactor = 1.0;
    switch (m_config.curve) {
    case ResponseCurve::Soft:
        curveFactor = std::pow(std::max(degreesPerReport, 0.0001), -0.10);
        break;
    case ResponseCurve::Sharp:
        curveFactor = std::pow(std::max(degreesPerReport, 0.0001), 0.10);
        break;
    case ResponseCurve::Linear:
        break;
    }
    curveFactor = clampDouble(curveFactor, 0.25, 4.0);

    const double acceleration = clampDouble(m_config.acceleration, 0.0, 5.0);
    const double accelerationFactor = 1.0 + acceleration * std::min(4.0, rpm / 120.0);
    const double sign = m_config.invertDirection ? -1.0 : 1.0;
    const double outputUnits = rotationDegrees * sign * m_config.sensitivity *
            m_config.outputGain * curveFactor * accelerationFactor;

    return JogProcessResult{
            true,
            raw,
            smoothed,
            rotationDegrees,
            outputUnits,
            rpm};
}

} // namespace zenith::mouse
