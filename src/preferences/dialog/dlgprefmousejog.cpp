#include "preferences/dialog/dlgprefmousejog.h"

#include <QGridLayout>
#include <QHBoxLayout>
#include <QSignalBlocker>
#include <QTabWidget>

#include <algorithm>
#include <cmath>

#include "input/mouse/mouseinputmanager.h"
#include "moc_dlgprefmousejog.cpp"

namespace {

using zenith::mouse::MouseInputManager;

constexpr int kCalibrationAngleFullTurnIndex = 2;
constexpr int kCalibrationAngleCustomIndex = 3;
constexpr int kUiUpdateIntervalMs = 50;
// Movement per report that fills the indicator
constexpr double kFullScaleDegrees = 10.0;
// Show the last movement for a moment, reports arrive faster than the UI updates
constexpr qint64 kMovementHoldMs = 150;

QString joinMessages(const std::vector<std::string>& messages) {
    QStringList lines;
    for (const std::string& message : messages) {
        lines << QString::fromStdString(message);
    }
    return lines.join(QStringLiteral(" "));
}

} // namespace

DlgPrefMouseJog::DlgPrefMouseJog(
        QWidget* pParent, zenith::mouse::MouseInputManager* pMouseInputManager)
        : DlgPreferencePage(pParent),
          m_pMouseInputManager(pMouseInputManager) {
    QVBoxLayout* pMainLayout = new QVBoxLayout(this);

    m_pBackendWarning = new QLabel(this);
    m_pBackendWarning->setWordWrap(true);
    m_pBackendWarning->hide();
    pMainLayout->addWidget(m_pBackendWarning);

    m_pTabs = new QTabWidget(this);
    m_pTabs->addTab(buildDeckPanel(MouseInputManager::kLeftDeck),
            tr("Left Deck Jog"));
    m_pTabs->addTab(buildDeckPanel(MouseInputManager::kRightDeck),
            tr("Right Deck Jog"));
    pMainLayout->addWidget(m_pTabs, 1);

    m_pStatusMessage = new QLabel(this);
    m_pStatusMessage->setWordWrap(true);
    pMainLayout->addWidget(m_pStatusMessage);

    m_pUpdateTimer = new QTimer(this);
    m_pUpdateTimer->setInterval(kUiUpdateIntervalMs);
    connect(m_pUpdateTimer, &QTimer::timeout, this, &DlgPrefMouseJog::updateLiveState);

    connect(m_pMouseInputManager,
            &MouseInputManager::devicesChanged,
            this,
            &DlgPrefMouseJog::refreshDeviceLists);
    connect(m_pMouseInputManager,
            &MouseInputManager::errorOccurred,
            this,
            &DlgPrefMouseJog::updateBackendWarning);

    setScrollSafeGuardForAllInputWidgets(this);
    slotUpdate();
}

QWidget* DlgPrefMouseJog::buildDeckPanel(int deck) {
    DeckPanel& panel = m_panels[deck];
    QWidget* pPanel = new QWidget(this);
    QVBoxLayout* pLayout = new QVBoxLayout(pPanel);

    QGroupBox* pDeviceGroup = new QGroupBox(tr("Mouse Device"), pPanel);
    QFormLayout* pDeviceForm = new QFormLayout(pDeviceGroup);
    panel.pEnabled = new QCheckBox(tr("Enable mouse jog for this deck"), pDeviceGroup);
    pDeviceForm->addRow(panel.pEnabled);

    QWidget* pDeviceRow = new QWidget(pDeviceGroup);
    QHBoxLayout* pDeviceRowLayout = new QHBoxLayout(pDeviceRow);
    pDeviceRowLayout->setContentsMargins(0, 0, 0, 0);
    panel.pDevice = new QComboBox(pDeviceRow);
    panel.pDevice->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    panel.pRefreshDevices = new QPushButton(tr("Refresh"), pDeviceRow);
    pDeviceRowLayout->addWidget(panel.pDevice, 1);
    pDeviceRowLayout->addWidget(panel.pRefreshDevices);
    pDeviceForm->addRow(tr("Assigned mouse"), pDeviceRow);
    panel.pDeviceState = new QLabel(pDeviceGroup);
    pDeviceForm->addRow(tr("Connection"), panel.pDeviceState);
    pLayout->addWidget(pDeviceGroup);

    QGroupBox* pResponseGroup = new QGroupBox(tr("Jog Response"), pPanel);
    QFormLayout* pResponseForm = new QFormLayout(pResponseGroup);
    panel.pAxis = new QComboBox(pResponseGroup);
    panel.pAxis->addItem(tr("Horizontal (X)"), 0);
    panel.pAxis->addItem(tr("Vertical (Y)"), 1);
    panel.pAxis->addItem(tr("Combined (magnitude)"), 2);
    pResponseForm->addRow(tr("Movement axis"), panel.pAxis);

    panel.pCountsPerRevolution = new QLabel(pResponseGroup);
    pResponseForm->addRow(tr("Counts / revolution"), panel.pCountsPerRevolution);
    panel.pCalibratedState = new QLabel(pResponseGroup);
    pResponseForm->addRow(tr("Calibration"), panel.pCalibratedState);

    panel.pSensitivity = new QDoubleSpinBox(pResponseGroup);
    panel.pSensitivity->setObjectName(QStringLiteral("sensitivity%1").arg(deck));
    panel.pSensitivity->setRange(0.01, 100.0);
    panel.pSensitivity->setSingleStep(0.1);
    panel.pSensitivity->setDecimals(3);
    pResponseForm->addRow(tr("Sensitivity"), panel.pSensitivity);

    panel.pGain = new QDoubleSpinBox(pResponseGroup);
    panel.pGain->setRange(0.01, 100.0);
    panel.pGain->setSingleStep(0.1);
    panel.pGain->setDecimals(3);
    pResponseForm->addRow(tr("Output gain"), panel.pGain);

    panel.pCurve = new QComboBox(pResponseGroup);
    panel.pCurve->addItem(tr("Linear"), 0);
    panel.pCurve->addItem(tr("Soft (boost small moves)"), 1);
    panel.pCurve->addItem(tr("Sharp (boost fast moves)"), 2);
    pResponseForm->addRow(tr("Response curve"), panel.pCurve);

    panel.pDeadZone = new QSpinBox(pResponseGroup);
    panel.pDeadZone->setRange(0, 1000);
    pResponseForm->addRow(tr("Dead zone (counts)"), panel.pDeadZone);

    panel.pSmoothing = new QDoubleSpinBox(pResponseGroup);
    panel.pSmoothing->setRange(0.0, 0.95);
    panel.pSmoothing->setSingleStep(0.05);
    panel.pSmoothing->setDecimals(2);
    pResponseForm->addRow(tr("Smoothing (0 = off)"), panel.pSmoothing);

    panel.pAcceleration = new QDoubleSpinBox(pResponseGroup);
    panel.pAcceleration->setRange(0.0, 5.0);
    panel.pAcceleration->setSingleStep(0.1);
    panel.pAcceleration->setDecimals(2);
    pResponseForm->addRow(tr("Acceleration (0 = off)"), panel.pAcceleration);

    panel.pInvert = new QCheckBox(tr("Invert rotation direction"), pResponseGroup);
    pResponseForm->addRow(panel.pInvert);

    panel.pMouseButtonTouch = new QCheckBox(
            tr("Held left mouse button activates Touch / Scratch mode"),
            pResponseGroup);
    pResponseForm->addRow(panel.pMouseButtonTouch);
    pLayout->addWidget(pResponseGroup);

    QGroupBox* pCalibrationGroup = new QGroupBox(tr("Physical Calibration"), pPanel);
    QFormLayout* pCalibrationForm = new QFormLayout(pCalibrationGroup);
    panel.pCalibrationAngle = new QComboBox(pCalibrationGroup);
    panel.pCalibrationAngle->addItem(tr("90 degrees"), 90.0);
    panel.pCalibrationAngle->addItem(tr("180 degrees"), 180.0);
    panel.pCalibrationAngle->addItem(tr("360 degrees (one turn)"), 360.0);
    panel.pCalibrationAngle->addItem(tr("Custom angle"), 0.0);
    panel.pCalibrationAngle->setCurrentIndex(kCalibrationAngleFullTurnIndex);
    pCalibrationForm->addRow(tr("Rotation to measure"), panel.pCalibrationAngle);

    panel.pCustomAngle = new QDoubleSpinBox(pCalibrationGroup);
    panel.pCustomAngle->setRange(1.0, 3600.0);
    panel.pCustomAngle->setSingleStep(10.0);
    panel.pCustomAngle->setDecimals(1);
    panel.pCustomAngle->setValue(360.0);
    panel.pCustomAngle->setEnabled(false);
    pCalibrationForm->addRow(tr("Custom angle (degrees)"), panel.pCustomAngle);

    QWidget* pCalibrationButtons = new QWidget(pCalibrationGroup);
    QHBoxLayout* pCalibrationButtonsLayout = new QHBoxLayout(pCalibrationButtons);
    pCalibrationButtonsLayout->setContentsMargins(0, 0, 0, 0);
    panel.pStartCalibration = new QPushButton(tr("Start"), pCalibrationButtons);
    panel.pCancelCalibration = new QPushButton(tr("Cancel"), pCalibrationButtons);
    panel.pFinishCalibration = new QPushButton(tr("Finish"), pCalibrationButtons);
    pCalibrationButtonsLayout->addWidget(panel.pStartCalibration);
    pCalibrationButtonsLayout->addWidget(panel.pCancelCalibration);
    pCalibrationButtonsLayout->addWidget(panel.pFinishCalibration);
    pCalibrationForm->addRow(pCalibrationButtons);

    panel.pCalibrationProgress = new QProgressBar(pCalibrationGroup);
    panel.pCalibrationProgress->setRange(0, 1000);
    pCalibrationForm->addRow(tr("Progress"), panel.pCalibrationProgress);
    panel.pCalibrationCounts = new QLabel(pCalibrationGroup);
    pCalibrationForm->addRow(tr("Measured"), panel.pCalibrationCounts);
    panel.pCalibrationMessage = new QLabel(pCalibrationGroup);
    panel.pCalibrationMessage->setWordWrap(true);
    pCalibrationForm->addRow(panel.pCalibrationMessage);
    pLayout->addWidget(pCalibrationGroup);

    QGroupBox* pMonitorGroup = new QGroupBox(
            tr("Movement Indicator / Test Area"), pPanel);
    QFormLayout* pMonitorForm = new QFormLayout(pMonitorGroup);
    panel.pMovementIndicator = new QProgressBar(pMonitorGroup);
    panel.pMovementIndicator->setRange(0, 1000);
    pMonitorForm->addRow(tr("Rotation activity"), panel.pMovementIndicator);
    panel.pMovementValue = new QLabel(tr("No movement"), pMonitorGroup);
    pMonitorForm->addRow(tr("Last delta"), panel.pMovementValue);
    panel.pTouchState = new QLabel(tr("Normal Jog (pitch bend)"), pMonitorGroup);
    pMonitorForm->addRow(tr("Current mode"), panel.pTouchState);
    pLayout->addWidget(pMonitorGroup);

    connect(panel.pRefreshDevices, &QPushButton::clicked,
            this, &DlgPrefMouseJog::refreshDevicesFromBackend);
    connect(panel.pStartCalibration, &QPushButton::clicked,
            this, [this, deck]() { startCalibration(deck); });
    connect(panel.pCancelCalibration, &QPushButton::clicked,
            this, [this, deck]() { cancelCalibration(deck); });
    connect(panel.pFinishCalibration, &QPushButton::clicked,
            this, [this, deck]() { finishCalibration(deck); });
    connect(panel.pCalibrationAngle,
            QOverload<int>::of(&QComboBox::currentIndexChanged),
            this,
            [pCustomAngle = panel.pCustomAngle](int index) {
                pCustomAngle->setEnabled(index == kCalibrationAngleCustomIndex);
            });
    connect(panel.pDevice,
            QOverload<int>::of(&QComboBox::currentIndexChanged),
            this,
            &DlgPrefMouseJog::updateDeviceState);

    return pPanel;
}

void DlgPrefMouseJog::slotShow() {
    // Starts capturing if it isn't running yet
    m_pMouseInputManager->refreshDevices();
    updateBackendWarning();
    m_pUpdateTimer->start();
}

void DlgPrefMouseJog::slotHide() {
    m_pUpdateTimer->stop();
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        cancelCalibration(deck);
    }
}

void DlgPrefMouseJog::slotUpdate() {
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        loadDeck(deck, m_pMouseInputManager->config(deck));
    }
    updateBackendWarning();
    m_pStatusMessage->clear();
}

void DlgPrefMouseJog::slotApply() {
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        m_pMouseInputManager->setConfig(deck, readConfig(deck));
    }
    m_pMouseInputManager->saveConfig();
    m_pStatusMessage->setText(tr("Mouse jog settings applied."));
}

void DlgPrefMouseJog::slotResetToDefaults() {
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        loadDeck(deck, MouseInputManager::defaultConfig());
    }
}

void DlgPrefMouseJog::updateBackendWarning() {
    const QString error = m_pMouseInputManager->lastError();
    m_pBackendWarning->setText(kWarningIconHtmlString + error);
    m_pBackendWarning->setVisible(!error.isEmpty());
}

void DlgPrefMouseJog::refreshDevicesFromBackend() {
    m_pMouseInputManager->refreshDevices();
    updateBackendWarning();
}

void DlgPrefMouseJog::refreshDeviceLists() {
    // Keep the current selection, it might not have been applied yet
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        updateDeviceCombo(deck, m_panels[deck].pDevice->currentData().toString());
    }
}

void DlgPrefMouseJog::updateDeviceCombo(int deck, const QString& selectedId) {
    QComboBox* pDevice = m_panels[deck].pDevice;
    {
        const QSignalBlocker blocker(pDevice);
        pDevice->clear();
        pDevice->addItem(tr("None"), QString());
        for (const auto& device : m_pMouseInputManager->devices()) {
            const QString id = QString::fromStdString(device.id);
            pDevice->addItem(QString::fromStdString(device.displayName), id);
            // Tells identical mice apart
            pDevice->setItemData(pDevice->count() - 1, id, Qt::ToolTipRole);
        }
        int index = selectedId.isEmpty() ? 0 : pDevice->findData(selectedId);
        if (index < 0) {
            // Keep the assignment, so that applying other settings while the
            // mouse is unplugged doesn't remove it.
            pDevice->addItem(tr("Disconnected mouse (%1)").arg(selectedId), selectedId);
            index = pDevice->count() - 1;
        }
        pDevice->setCurrentIndex(index);
    }
    updateDeviceState();
}

void DlgPrefMouseJog::updateDeviceState() {
    const auto devices = m_pMouseInputManager->devices();
    const QString leftId = m_panels[MouseInputManager::kLeftDeck]
                                   .pDevice->currentData()
                                   .toString();
    const QString rightId = m_panels[MouseInputManager::kRightDeck]
                                    .pDevice->currentData()
                                    .toString();
    for (DeckPanel& panel : m_panels) {
        const std::string id =
                panel.pDevice->currentData().toString().toStdString();
        if (id.empty()) {
            panel.pDeviceState->setText(tr("No mouse assigned"));
        } else if (std::none_of(devices.cbegin(),
                           devices.cend(),
                           [&id](const auto& device) { return device.id == id; })) {
            panel.pDeviceState->setText(tr("Not connected"));
        } else if (leftId == rightId) {
            panel.pDeviceState->setText(
                    tr("Connected. This mouse is selected for both decks and "
                       "will control them simultaneously."));
        } else {
            panel.pDeviceState->setText(tr("Connected"));
        }
    }
}

void DlgPrefMouseJog::loadDeck(
        int deck, const zenith::mouse::MouseJogConfig& cfg) {
    DeckPanel& panel = m_panels[deck];
    panel.pEnabled->setChecked(cfg.enabled);
    updateDeviceCombo(deck, QString::fromStdString(cfg.deviceId));
    panel.pAxis->setCurrentIndex(static_cast<int>(cfg.axis));
    panel.pInvert->setChecked(cfg.invertDirection);
    panel.pSensitivity->setValue(cfg.sensitivity);
    panel.pGain->setValue(cfg.outputGain);
    panel.pDeadZone->setValue(cfg.deadZoneCounts);
    panel.pSmoothing->setValue(cfg.smoothing);
    panel.pAcceleration->setValue(cfg.acceleration);
    panel.pCurve->setCurrentIndex(static_cast<int>(cfg.curve));
    panel.pMouseButtonTouch->setChecked(cfg.mouseButtonTouch);
    panel.countsPerRevolution = cfg.countsPerRevolution;
    panel.calibrated = cfg.calibrated;
    panel.calibrationAngle = cfg.calibrationAngle;
    panel.pCountsPerRevolution->setText(
            QString::number(cfg.countsPerRevolution, 'f', 1));
    panel.pCalibratedState->setText(cfg.calibrated
                    ? tr("Calibrated at %1°").arg(cfg.calibrationAngle, 0, 'f', 1)
                    : tr("Default (provisional)"));
    panel.pCalibrationMessage->clear();
}

zenith::mouse::MouseJogConfig DlgPrefMouseJog::readConfig(int deck) const {
    zenith::mouse::MouseJogConfig cfg = m_pMouseInputManager->config(deck);
    const DeckPanel& panel = m_panels[deck];
    cfg.enabled = panel.pEnabled->isChecked();
    cfg.deviceId = panel.pDevice->currentData().toString().toStdString();
    cfg.axis = static_cast<zenith::mouse::MouseAxis>(
            panel.pAxis->currentIndex());
    cfg.invertDirection = panel.pInvert->isChecked();
    cfg.sensitivity = panel.pSensitivity->value();
    cfg.outputGain = panel.pGain->value();
    cfg.deadZoneCounts = panel.pDeadZone->value();
    cfg.smoothing = panel.pSmoothing->value();
    cfg.acceleration = panel.pAcceleration->value();
    cfg.curve = static_cast<zenith::mouse::ResponseCurve>(
            panel.pCurve->currentIndex());
    cfg.mouseButtonTouch = panel.pMouseButtonTouch->isChecked();
    cfg.countsPerRevolution = panel.countsPerRevolution;
    cfg.calibrated = panel.calibrated;
    cfg.calibrationAngle = panel.calibrationAngle;
    return cfg;
}

double DlgPrefMouseJog::selectedCalibrationAngle(int deck) const {
    const DeckPanel& panel = m_panels[deck];
    if (panel.pCalibrationAngle->currentIndex() == kCalibrationAngleCustomIndex) {
        return panel.pCustomAngle->value();
    }
    return panel.pCalibrationAngle->currentData().toDouble();
}

void DlgPrefMouseJog::startCalibration(int deck) {
    // Measure the mouse and axis shown, which might not have been applied yet
    const zenith::mouse::MouseJogConfig cfg = readConfig(deck);
    if (!m_pMouseInputManager->startCalibration(deck,
                cfg.deviceId,
                cfg.axis,
                selectedCalibrationAngle(deck))) {
        showCalibrationMessage(deck,
                tr("Select a connected mouse before starting calibration."),
                true);
        return;
    }
    showCalibrationMessage(deck,
            tr("Rotate the jog wheel steadily through the selected angle, then "
               "press Finish."),
            false);
    updateLiveState();
}

void DlgPrefMouseJog::cancelCalibration(int deck) {
    m_pMouseInputManager->cancelCalibration(deck);
    m_panels[deck].pCalibrationMessage->clear();
    updateLiveState();
}

void DlgPrefMouseJog::finishCalibration(int deck) {
    const zenith::mouse::CalibrationResult result =
            m_pMouseInputManager->finishCalibration(deck);
    updateLiveState();
    if (!result.valid) {
        showCalibrationMessage(deck, joinMessages(result.errors), true);
        return;
    }
    // Only take over the calibration. Other changes in this panel still need
    // to be applied.
    zenith::mouse::MouseJogConfig cfg = readConfig(deck);
    const zenith::mouse::MouseJogConfig saved = m_pMouseInputManager->config(deck);
    cfg.deviceId = saved.deviceId;
    cfg.axis = saved.axis;
    cfg.countsPerRevolution = saved.countsPerRevolution;
    cfg.calibrated = saved.calibrated;
    cfg.calibrationAngle = saved.calibrationAngle;
    loadDeck(deck, cfg);
    QString message = tr("Calibration saved: %1 counts/revolution.")
                              .arg(result.countsPerRevolution, 0, 'f', 1);
    if (!result.warnings.empty()) {
        message += QChar(' ') + joinMessages(result.warnings);
    }
    showCalibrationMessage(deck, message, false);
}

void DlgPrefMouseJog::updateLiveState() {
    for (int deck = 0; deck < MouseInputManager::kDeckCount; ++deck) {
        DeckPanel& panel = m_panels[deck];

        const auto snapshot = m_pMouseInputManager->calibrationSnapshot(deck);
        panel.pStartCalibration->setEnabled(!snapshot.active);
        panel.pCancelCalibration->setEnabled(snapshot.active);
        panel.pFinishCalibration->setEnabled(snapshot.active);
        panel.pCalibrationProgress->setValue(
                static_cast<int>(snapshot.progressFraction * 1000.0));
        if (snapshot.active) {
            panel.pCalibrationCounts->setText(
                    tr("%1 counts (%2 events, %3 counts/revolution estimated)")
                            .arg(snapshot.totalAbsoluteCounts, 0, 'f', 0)
                            .arg(snapshot.eventCount)
                            .arg(snapshot.estimatedCountsPerRevolution, 0, 'f', 1));
        }

        const auto status = m_pMouseInputManager->deckStatus(deck);
        const bool moving = status.msSinceMovement >= 0 &&
                status.msSinceMovement < kMovementHoldMs;
        const double degrees = moving ? status.lastOutputUnits : 0.0;
        panel.pMovementIndicator->setValue(static_cast<int>(
                std::min(1.0, std::abs(degrees) / kFullScaleDegrees) * 1000.0));
        if (degrees > 0.0) {
            panel.pMovementValue->setText(
                    tr("%1° (forward)").arg(degrees, 0, 'f', 2));
        } else if (degrees < 0.0) {
            panel.pMovementValue->setText(
                    tr("%1° (backward)").arg(degrees, 0, 'f', 2));
        } else {
            panel.pMovementValue->setText(tr("No movement"));
        }
        panel.pTouchState->setText(status.touchHeld
                        ? tr("Touch / Scratch / Seek (held)")
                        : tr("Normal Jog (pitch bend)"));
    }
}

void DlgPrefMouseJog::showCalibrationMessage(
        int deck, const QString& message, bool isError) {
    m_panels[deck].pCalibrationMessage->setText(
            isError ? kWarningIconHtmlString + message : message);
}
