#include "input/mouse/mousecalibration.h"

#include <algorithm>
#include <chrono>

namespace zenith::mouse {

namespace {

int64_t nowNs() {
    return std::chrono::duration_cast<std::chrono::nanoseconds>(
            std::chrono::steady_clock::now().time_since_epoch())
            .count();
}

} // namespace

MouseCalibration::MouseCalibration(std::string deviceId,
        MouseAxis axis,
        double angleDegrees,
        double referenceCountsPerRevolution)
        : m_deviceId(std::move(deviceId)),
          m_axis(axis),
          m_angleDegrees(angleDegrees),
          m_referenceCpr(referenceCountsPerRevolution <= 0.0
                          ? 1.0
                          : referenceCountsPerRevolution) {
}

void MouseCalibration::start() {
    m_active = true;
    reset();
}

void MouseCalibration::stop() {
    m_active = false;
}

void MouseCalibration::reset() {
    m_totalAbsolute = 0.0;
    m_signed = 0.0;
    m_eventCount = 0;
    m_lastAxisValue = 0;
    m_startedTimestampNs = nowNs();
    m_lastTimestampNs = m_startedTimestampNs;
}

void MouseCalibration::addDelta(int dx, int dy) {
    if (dx == 0 && dy == 0) {
        return;
    }
    const int value = selectAxisValue(dx, dy, m_axis);
    if (value == 0 || !m_active) {
        return;
    }

    m_totalAbsolute += std::abs(value);
    m_signed += value;
    m_eventCount++;
    m_lastAxisValue = value;
    m_lastTimestampNs = nowNs();
}

double MouseCalibration::elapsedSeconds() const {
    if (m_eventCount == 0 || m_lastTimestampNs <= m_startedTimestampNs) {
        return 0.0;
    }
    return static_cast<double>(m_lastTimestampNs - m_startedTimestampNs) / 1e9;
}

CalibrationSnapshot MouseCalibration::snapshot() const {
    const double cpr = m_angleDegrees > 0.0
            ? m_totalAbsolute * 360.0 / m_angleDegrees
            : 0.0;
    const double target = std::max(
            1.0, m_referenceCpr * m_angleDegrees / 360.0);
    return CalibrationSnapshot{
            m_active,
            m_deviceId,
            m_axis,
            m_angleDegrees,
            m_totalAbsolute,
            m_signed,
            m_eventCount,
            cpr,
            m_referenceCpr,
            clampDouble(m_totalAbsolute / target, 0.0, 1.0),
            elapsedSeconds(),
            m_lastAxisValue};
}

CalibrationResult MouseCalibration::finish() {
    m_active = false;

    CalibrationResult result;
    result.angleDegrees = m_angleDegrees;
    result.totalAbsoluteCounts = m_totalAbsolute;
    result.signedCounts = m_signed;
    result.eventCount = m_eventCount;
    result.durationSeconds = elapsedSeconds();
    result.countsPerRevolution = m_angleDegrees > 0.0
            ? m_totalAbsolute * 360.0 / m_angleDegrees
            : 0.0;

    if (m_angleDegrees <= 0.0 || m_angleDegrees > 3600.0) {
        result.errors.push_back(
                "Calibration angle must be greater than 0 and no more than 3600 degrees.");
    }
    if (m_eventCount == 0 || m_totalAbsolute < 1.0) {
        result.errors.push_back(
                "No movement was measured. Select the correct mouse and axis, then "
                "rotate the wheel during calibration.");
    }
    if (result.countsPerRevolution > 0.0 && result.countsPerRevolution < 100.0) {
        result.warnings.push_back(
                "Measured counts/revolution is very low. Check that the selected "
                "axis is the one that moves when the wheel turns.");
    }
    if (result.countsPerRevolution > 5000000.0) {
        result.warnings.push_back(
                "Measured counts/revolution is extremely high. Check the selected "
                "axis and try a shorter calibration angle.");
    }
    if (m_totalAbsolute > 40.0) {
        const double directionRatio = std::abs(m_signed) / m_totalAbsolute;
        if (directionRatio < 0.55) {
            result.warnings.push_back(
                    "The wheel changed direction significantly during calibration. "
                    "For best results, rotate steadily in one direction.");
        }
    }
    if (m_eventCount < 5) {
        result.warnings.push_back(
                "Very few movement reports were captured. Repeat the calibration "
                "if the wheel was moved slowly.");
    }

    result.valid = result.errors.empty() && result.countsPerRevolution > 0.0;
    return result;
}

} // namespace zenith::mouse
