#pragma once

#include <QCheckBox>
#include <QComboBox>
#include <QDoubleSpinBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QLabel>
#include <QProgressBar>
#include <QPushButton>
#include <QSpinBox>
#include <QTabWidget>
#include <QTimer>
#include <QVBoxLayout>

#include <array>

#include "input/mouse/mousejogtypes.h"
#include "preferences/dialog/dlgpreferencepage.h"

namespace zenith::mouse {
class MouseInputManager;
}

/// Native Mixxx Preferences page for ZENITH DJ dual mouse jog wheels.
/// All settings are persisted through the manager into mixxx.cfg.
class DlgPrefMouseJog final : public DlgPreferencePage {
    Q_OBJECT

  public:
    DlgPrefMouseJog(QWidget* pParent,
            zenith::mouse::MouseInputManager* pMouseInputManager);

  public slots:
    void slotUpdate() override;
    void slotApply() override;
    void slotResetToDefaults() override;
    void slotShow() override;
    void slotHide() override;

  private slots:
    void refreshDeviceLists();
    void refreshDevicesFromBackend();
    void startCalibration(int deck);
    void cancelCalibration(int deck);
    void finishCalibration(int deck);
    void updateLiveState();
    void updateDeviceState();
    void updateBackendWarning();

  private:
    struct DeckPanel {
        QCheckBox* pEnabled = nullptr;
        QComboBox* pDevice = nullptr;
        QPushButton* pRefreshDevices = nullptr;
        QLabel* pDeviceState = nullptr;
        QComboBox* pAxis = nullptr;
        QCheckBox* pInvert = nullptr;
        QDoubleSpinBox* pSensitivity = nullptr;
        QDoubleSpinBox* pGain = nullptr;
        QSpinBox* pDeadZone = nullptr;
        QDoubleSpinBox* pSmoothing = nullptr;
        QDoubleSpinBox* pAcceleration = nullptr;
        QComboBox* pCurve = nullptr;
        QCheckBox* pMouseButtonTouch = nullptr;
        QLabel* pCountsPerRevolution = nullptr;
        QLabel* pCalibratedState = nullptr;
        QComboBox* pCalibrationAngle = nullptr;
        QDoubleSpinBox* pCustomAngle = nullptr;
        QPushButton* pStartCalibration = nullptr;
        QPushButton* pCancelCalibration = nullptr;
        QPushButton* pFinishCalibration = nullptr;
        QProgressBar* pCalibrationProgress = nullptr;
        QLabel* pCalibrationCounts = nullptr;
        QLabel* pCalibrationMessage = nullptr;
        QProgressBar* pMovementIndicator = nullptr;
        QLabel* pMovementValue = nullptr;
        QLabel* pTouchState = nullptr;

        // Calibration shown in the labels above
        double countsPerRevolution = 0.0;
        bool calibrated = false;
        double calibrationAngle = 0.0;
    };

    QWidget* buildDeckPanel(int deck);
    void loadDeck(int deck, const zenith::mouse::MouseJogConfig& cfg);
    zenith::mouse::MouseJogConfig readConfig(int deck) const;
    void updateDeviceCombo(int deck, const QString& selectedId);
    void showCalibrationMessage(int deck, const QString& message, bool isError);
    [[nodiscard]] double selectedCalibrationAngle(int deck) const;

    zenith::mouse::MouseInputManager* m_pMouseInputManager;
    QTabWidget* m_pTabs = nullptr;
    std::array<DeckPanel, 2> m_panels;
    QLabel* m_pBackendWarning = nullptr;
    QLabel* m_pStatusMessage = nullptr;
    QTimer* m_pUpdateTimer = nullptr;
};
