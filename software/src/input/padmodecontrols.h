#pragma once

#include <QString>
#include <memory>
#include <vector>

class ControlPushButton;

namespace zenith {

/// Selects what the performance pads of a deck do. There is one control per
/// mode, e.g. [ZenithPads],left_hotcues and [ZenithPads],left_loops. Exactly
/// one of them is 1 per deck. Pressing a button selects its mode, releasing it
/// does nothing, so that hardware buttons can be mapped without a script.
class PadModeControls {
  public:
    PadModeControls();
    ~PadModeControls();

  private:
    void addDeck(const QString& prefix);

    std::vector<std::unique_ptr<ControlPushButton>> m_controls;
};

} // namespace zenith
