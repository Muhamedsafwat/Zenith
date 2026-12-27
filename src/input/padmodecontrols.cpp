#include "input/padmodecontrols.h"

#include "control/controlpushbutton.h"

namespace zenith {

PadModeControls::PadModeControls() {
    addDeck(QStringLiteral("left_"));
    addDeck(QStringLiteral("right_"));
}

PadModeControls::~PadModeControls() = default;

void PadModeControls::addDeck(const QString& prefix) {
    const auto create = [&](const QString& mode) {
        return m_controls
                .emplace_back(std::make_unique<ControlPushButton>(
                        ConfigKey(QStringLiteral("[ZenithPads]"), prefix + mode)))
                .get();
    };
    ControlPushButton* pHotcues = create(QStringLiteral("hotcues"));
    ControlPushButton* pLoops = create(QStringLiteral("loops"));

    const auto selectOnPress = [](ControlPushButton* pSelected, ControlPushButton* pOther) {
        pSelected->connectValueChangeRequest(
                pSelected,
                [pSelected, pOther](double value) {
                    if (value > 0) {
                        pOther->setAndConfirm(0.0);
                        pSelected->setAndConfirm(1.0);
                    }
                },
                Qt::DirectConnection);
    };
    selectOnPress(pHotcues, pLoops);
    selectOnPress(pLoops, pHotcues);
    pHotcues->setAndConfirm(1.0);
}

} // namespace zenith
