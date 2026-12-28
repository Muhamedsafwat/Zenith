#pragma once

#include <QElapsedTimer>
#include <QObject>
#include <QString>
#include <QTimer>
#include <array>
#include <memory>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

#include "input/mouse/mousecalibration.h"
#include "input/mouse/mouseinputbackend.h"
#include "input/mouse/mousejogprocessor.h"
#include "input/mouse/mousejogtypes.h"
#include "preferences/usersettings.h"
#include "util/alphabetafilter.h"

class ControlPushButton;
class ControlProxy;

namespace zenith::mouse {

/// Owns the native per-device mouse capture backend and translates relative
/// movement into Mixxx engine controls for two independent virtual jog wheels.
/// No MIDI messages are generated; no virtual MIDI devices are created.
class MouseInputManager : public QObject {
    Q_OBJECT

  public:
    static constexpr int kDeckCount = 2;
    static constexpr int kLeftDeck = 0;
    static constexpr int kRightDeck = 1;

    struct DeckStatus {
        bool touchHeld = false;
        bool deviceConnected = false;
        double lastOutputUnits = 0.0;
        /// Playback rate currently requested through scratch2.
        double scratchRate = 0.0;
        /// Milliseconds since the last accepted movement, -1 if none yet.
        qint64 msSinceMovement = -1;
    };

    explicit MouseInputManager(
            UserSettingsPointer pConfig, QObject* pParent = nullptr);
    /// Used by tests to supply a simulated capture backend.
    MouseInputManager(UserSettingsPointer pConfig,
            std::unique_ptr<MouseInputBackend> pBackend,
            QObject* pParent = nullptr);
    ~MouseInputManager() override;

    bool start();
    /// Starts capturing only if a mouse is assigned to an enabled deck. This
    /// avoids an Input Monitoring prompt on macOS for users who don't use mouse
    /// jog wheels. The preferences page starts capturing on demand.
    void startIfConfigured();
    void stop();
    [[nodiscard]] bool isRunning() const {
        return m_running;
    }

    void refreshDevices();
    [[nodiscard]] std::vector<MouseDeviceInfo> devices() const;

    [[nodiscard]] MouseJogConfig config(int deck) const;
    void setConfig(int deck, const MouseJogConfig& config);
    void saveConfig();
    [[nodiscard]] static MouseJogConfig defaultConfig();

    [[nodiscard]] DeckStatus deckStatus(int deck) const;
    [[nodiscard]] QString lastError() const;

    /// Measures the given mouse and axis. The device does not need to be
    /// assigned yet, a successful calibration assigns and saves it.
    bool startCalibration(int deck,
            const std::string& deviceId,
            MouseAxis axis,
            double angleDegrees);
    [[nodiscard]] CalibrationSnapshot calibrationSnapshot(int deck) const;
    CalibrationResult finishCalibration(int deck);
    void cancelCalibration(int deck);

    /// Dispatches queued input and then updates the engine controls for a
    /// period of elapsedSeconds. Called periodically by a timer.
    void process(double elapsedSeconds);

  signals:
    void devicesChanged();
    void errorOccurred(const QString& message);

  private slots:
    void onTick();

  private:
    struct DeckState {
        MouseJogConfig cfg;
        MouseJogProcessor processor;
        std::unique_ptr<MouseCalibration> calibration;
        DeckStatus status;
        QElapsedTimer sinceMovement;

        bool mouseButtonHeld = false;
        // Set when the wheel is turned while SHIFT is held
        bool shiftTouch = false;
        // Net movement in degrees since SHIFT was pressed
        double shiftUnits = 0.0;
        // Movement in degrees not yet handed over to the engine.
        double pendingUnits = 0.0;
        // How long the engine has not picked up the last jog value.
        double jogStalledSeconds = 0.0;
        AlphaBetaFilter scratchFilter;
        // Time not yet covered by a filter step
        double scratchSeconds = 0.0;

        std::unique_ptr<ControlPushButton> pTouchControl;
        std::unique_ptr<ControlProxy> pJog;
        std::unique_ptr<ControlProxy> pScratch2;
        std::unique_ptr<ControlProxy> pScratch2Enable;
        std::unique_ptr<ControlProxy> pPlay;
        std::unique_ptr<ControlProxy> pRateRatio;
        std::unique_ptr<ControlProxy> pReverse;
    };

    void loadConfig();
    // These are called on the backend's input thread
    void onRawInput(const RawMouseEvent& event);
    void onDevicesChanged(const std::vector<MouseDeviceInfo>& devices);
    void onBackendError(const std::string& message);

    void drainQueue();
    void processEvent(const RawMouseEvent& event);
    void updateTouchState(DeckState* pState);
    void updateScratch(DeckState* pState, double elapsedSeconds);
    void updateJog(DeckState* pState, double elapsedSeconds);
    void updateConnectionState(DeckState* pState);

    UserSettingsPointer m_pConfig;
    std::unique_ptr<MouseInputBackend> m_pBackend;
    std::unique_ptr<ControlPushButton> m_pShiftControl;
    std::array<DeckState, kDeckCount> m_decks;
    std::vector<MouseDeviceInfo> m_devices;
    QTimer m_tickTimer;
    QElapsedTimer m_tickElapsed;
    bool m_running = false;
    QString m_lastError;

    // Raw input callbacks happen on the backend's thread. They only queue data,
    // all engine and Qt access happens on the manager's (GUI) thread.
    std::mutex m_queueMutex;
    std::vector<RawMouseEvent> m_pendingEvents;
    std::optional<std::vector<MouseDeviceInfo>> m_pendingDevices;
    std::optional<std::string> m_pendingError;
};

} // namespace zenith::mouse
