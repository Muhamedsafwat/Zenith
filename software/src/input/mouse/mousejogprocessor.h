#pragma once

#include "input/mouse/mousejogtypes.h"

namespace zenith::mouse {

/// Converts raw relative mouse counts from one deck's assigned device into
/// shaped rotation units. Pure C++ so it can be unit-tested without Qt or OS
/// input APIs. The pipeline is:
///   raw counts -> dead zone (with carry) -> smoothing -> degrees (counts/rev)
///   -> response curve -> acceleration -> invert * sensitivity * gain.
class MouseJogProcessor {
  public:
    MouseJogProcessor();
    explicit MouseJogProcessor(const MouseJogConfig& config);

    void setConfig(const MouseJogConfig& config);
    JogProcessResult process(int dx, int dy, int64_t timestampNs);
    void reset();

  private:
    MouseJogConfig m_config;
    double m_smoothedCounts = 0.0;
    double m_deadZoneCarry = 0.0;
    int64_t m_lastTimestampNs = 0;
    bool m_hasTimestamp = false;
};

} // namespace zenith::mouse
