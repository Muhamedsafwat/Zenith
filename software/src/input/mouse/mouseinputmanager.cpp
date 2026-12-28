#include "input/mouse/mouseinputmanager.h"

#include <QtDebug>
#include <algorithm>
#include <cmath>
#include <utility>

#include "control/controlproxy.h"
#include "control/controlpushbutton.h"
#include "moc_mouseinputmanager.cpp"

namespace zenith::mouse {

namespace {

const QString kConfigGroup = QStringLiteral("[ZenithMouseJog]");
const QString kControlGroup = QStringLiteral("[ZenithJog]");

constexpr int kTickIntervalMs = 4;

// A record at 33 1/3 rpm turns 200 degrees per second, so turning the wheel
// at that speed while touching it plays the track at its original speed.
constexpr double kDegreesPerSecondAtNormalSpeed = 200.0;

// Same filter parameters as most of the controller mappings shipped with Mixxx
// pass to engine.scratchEnable(). The filter tracks the platter position, so
// all movement ends up in the track position.
constexpr double kScratchFilterDt = 0.001;
constexpr double kScratchAlpha = 1.0 / 8;
constexpr double kScratchBeta = kScratchAlpha / 32;
constexpr int kMaxScratchFilterSteps = 250;
constexpr double kScratchRateEpsilon = 0.0001;

// SHIFT is shared by both decks. Require some movement, so that a vibrating
// table doesn't stop the other deck.
constexpr double kShiftTouchDegrees = 1.0;

// The engine consumes 'jog' once per audio buffer. If it doesn't, there is
// nothing to nudge (e.g. no track is loaded) and we must not hoard movement.
constexpr double kJogStallTimeoutSeconds = 0.5;

QString deckPrefix(int deck) {
    return deck == MouseInputManager::kLeftDeck ? QStringLiteral("left_")
                                                : QStringLiteral("right_");
}

QString deckGroup(int deck) {
    return deck == MouseInputManager::kLeftDeck ? QStringLiteral("[Channel1]")
                                                : QStringLiteral("[Channel2]");
}

ConfigKey configKey(int deck, const QString& name) {
    return ConfigKey(kConfigGroup, deckPrefix(deck) + name);
}

bool isValidDeck(int deck) {
    return deck >= 0 && deck < MouseInputManager::kDeckCount;
}

} // namespace

MouseInputManager::MouseInputManager(
        UserSettingsPointer pConfig, QObject* pParent)
        : MouseInputManager(std::move(pConfig), createMouseInputBackend(), pParent) {
}

MouseInputManager::MouseInputManager(UserSettingsPointer pConfig,
        std::unique_ptr<MouseInputBackend> pBackend,
        QObject* pParent)
        : QObject(pParent),
          m_pConfig(std::move(pConfig)),
          m_pBackend(std::move(pBackend)),
          m_pShiftControl(std::make_unique<ControlPushButton>(
                  ConfigKey(kControlGroup, QStringLiteral("shift")))) {
    for (int deck = 0; deck < kDeckCount; ++deck) {
        DeckState& state = m_decks[deck];
        const QString group = deckGroup(deck);
        // A push button, so that MIDI Note On/Off messages can be mapped to it
        // without a script.
        state.pTouchControl = std::make_unique<ControlPushButton>(
                ConfigKey(kControlGroup, deckPrefix(deck) + QStringLiteral("touch")));
        state.pJog = std::make_unique<ControlProxy>(
                group, QStringLiteral("jog"));
        state.pScratch2 = std::make_unique<ControlProxy>(
                group, QStringLiteral("scratch2"));
        state.pScratch2Enable = std::make_unique<ControlProxy>(
                group, QStringLiteral("scratch2_enable"));
        state.pPlay = std::make_unique<ControlProxy>(
                group, QStringLiteral("play"));
        state.pRateRatio = std::make_unique<ControlProxy>(
                group, QStringLiteral("rate_ratio"));
        state.pReverse = std::make_unique<ControlProxy>(
                group, QStringLiteral("reverse"));
    }

    loadConfig();

    m_pBackend->setInputCallback([this](const RawMouseEvent& event) {
        onRawInput(event);
    });
    m_pBackend->setDevicesCallback([this](const std::vector<MouseDeviceInfo>& devices) {
        onDevicesChanged(devices);
    });
    m_pBackend->setErrorCallback([this](const std::string& message) {
        onBackendError(message);
    });

    m_tickTimer.setInterval(kTickIntervalMs);
    m_tickTimer.setTimerType(Qt::PreciseTimer);
    connect(&m_tickTimer, &QTimer::timeout, this, &MouseInputManager::onTick);
}

MouseInputManager::~MouseInputManager() {
    stop();
}

// static
MouseJogConfig MouseInputManager::defaultConfig() {
    MouseJogConfig cfg;
    cfg.enabled = true;
    return cfg;
}

void MouseInputManager::loadConfig() {
    const MouseJogConfig defaults = defaultConfig();
    for (int deck = 0; deck < kDeckCount; ++deck) {
        const auto getDouble = [this, deck](const QString& name,
                                       double defaultValue,
                                       double min,
                                       double max) {
            bool ok = false;
            const double value =
                    m_pConfig->getValueString(configKey(deck, name)).toDouble(&ok);
            return ok && std::isfinite(value) ? clampDouble(value, min, max)
                                              : defaultValue;
        };
        const auto getIndex = [&getDouble](const QString& name, int max) {
            return static_cast<int>(getDouble(name, 0, 0, max));
        };

        MouseJogConfig cfg;
        cfg.enabled = m_pConfig->getValue(
                configKey(deck, QStringLiteral("enabled")), defaults.enabled);
        cfg.deviceId = m_pConfig->getValueString(
                                        configKey(deck, QStringLiteral("device")))
                               .toStdString();
        cfg.axis = static_cast<MouseAxis>(getIndex(
                QStringLiteral("axis"), static_cast<int>(MouseAxis::Combined)));
        cfg.invertDirection = m_pConfig->getValue(
                configKey(deck, QStringLiteral("invert")),
                defaults.invertDirection);
        cfg.countsPerRevolution = getDouble(QStringLiteral("cpr"),
                defaults.countsPerRevolution,
                1.0,
                10000000.0);
        cfg.calibrated = m_pConfig->getValue(
                configKey(deck, QStringLiteral("calibrated")),
                defaults.calibrated);
        cfg.calibrationAngle = getDouble(QStringLiteral("calibration_angle"),
                defaults.calibrationAngle,
                1.0,
                3600.0);
        cfg.sensitivity = getDouble(
                QStringLiteral("sensitivity"), defaults.sensitivity, 0.01, 100.0);
        cfg.outputGain = getDouble(
                QStringLiteral("gain"), defaults.outputGain, 0.01, 100.0);
        cfg.deadZoneCounts = static_cast<int>(getDouble(
                QStringLiteral("dead_zone"), defaults.deadZoneCounts, 0, 1000));
        cfg.smoothing = getDouble(
                QStringLiteral("smoothing"), defaults.smoothing, 0.0, 0.95);
        cfg.acceleration = getDouble(
                QStringLiteral("acceleration"), defaults.acceleration, 0.0, 5.0);
        cfg.curve = static_cast<ResponseCurve>(getIndex(
                QStringLiteral("curve"), static_cast<int>(ResponseCurve::Sharp)));
        cfg.mouseButtonTouch = m_pConfig->getValue(
                configKey(deck, QStringLiteral("mouse_touch")),
                defaults.mouseButtonTouch);
        setConfig(deck, cfg);
    }
}

void MouseInputManager::saveConfig() {
    for (int deck = 0; deck < kDeckCount; ++deck) {
        const MouseJogConfig& cfg = m_decks[deck].cfg;
        const auto setDouble = [this, deck](const QString& name, double value) {
            m_pConfig->setValue(configKey(deck, name), QString::number(value, 'g', 10));
        };
        m_pConfig->setValue(configKey(deck, QStringLiteral("enabled")), cfg.enabled);
        m_pConfig->setValue(configKey(deck, QStringLiteral("device")),
                QString::fromStdString(cfg.deviceId));
        m_pConfig->setValue(configKey(deck, QStringLiteral("axis")),
                static_cast<int>(cfg.axis));
        m_pConfig->setValue(configKey(deck, QStringLiteral("invert")), cfg.invertDirection);
        setDouble(QStringLiteral("cpr"), cfg.countsPerRevolution);
        m_pConfig->setValue(configKey(deck, QStringLiteral("calibrated")), cfg.calibrated);
        setDouble(QStringLiteral("calibration_angle"), cfg.calibrationAngle);
        setDouble(QStringLiteral("sensitivity"), cfg.sensitivity);
        setDouble(QStringLiteral("gain"), cfg.outputGain);
        m_pConfig->setValue(configKey(deck, QStringLiteral("dead_zone")), cfg.deadZoneCounts);
        setDouble(QStringLiteral("smoothing"), cfg.smoothing);
        setDouble(QStringLiteral("acceleration"), cfg.acceleration);
        m_pConfig->setValue(configKey(deck, QStringLiteral("curve")),
                static_cast<int>(cfg.curve));
        m_pConfig->setValue(configKey(deck, QStringLiteral("mouse_touch")),
                cfg.mouseButtonTouch);
    }
}

bool MouseInputManager::start() {
    if (m_running) {
        return true;
    }
    m_lastError.clear();
    if (!m_pBackend->start()) {
        m_lastError = QString::fromStdString(m_pBackend->lastError());
        qWarning() << "MouseInputManager: capturing failed:" << m_lastError;
        {
            // We report the error here already
            const std::lock_guard lock(m_queueMutex);
            m_pendingError.reset();
        }
        emit errorOccurred(m_lastError);
        return false;
    }
    m_running = true;
    onDevicesChanged(m_pBackend->devices());
    drainQueue();
    qDebug() << "MouseInputManager: capturing from" << m_devices.size() << "mice";
    m_tickElapsed.start();
    m_tickTimer.start();
    return true;
}

void MouseInputManager::startIfConfigured() {
    if (std::any_of(m_decks.cbegin(), m_decks.cend(), [](const DeckState& state) {
            return state.cfg.enabled && !state.cfg.deviceId.empty();
        })) {
        start();
    }
}

void MouseInputManager::stop() {
    if (!m_running) {
        return;
    }
    m_running = false;
    m_tickTimer.stop();
    m_pBackend->stop();
    {
        const std::lock_guard lock(m_queueMutex);
        m_pendingEvents.clear();
        m_pendingDevices.reset();
        m_pendingError.reset();
    }
    m_devices.clear();
    // This also releases the touch state, so that playback is never left in
    // scratch mode.
    for (DeckState& state : m_decks) {
        updateConnectionState(&state);
    }
}

void MouseInputManager::refreshDevices() {
    // Retry if capturing failed before, e.g. due to a missing permission
    if (!m_running && !start()) {
        return;
    }
    onDevicesChanged(m_pBackend->refreshDevices());
    drainQueue();
}

std::vector<MouseDeviceInfo> MouseInputManager::devices() const {
    return m_devices;
}

MouseJogConfig MouseInputManager::config(int deck) const {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return {};
    }
    return m_decks[deck].cfg;
}

void MouseInputManager::setConfig(int deck, const MouseJogConfig& config) {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return;
    }
    DeckState& state = m_decks[deck];
    if (config.deviceId != state.cfg.deviceId || !config.mouseButtonTouch) {
        // We may never see the button being released
        state.mouseButtonHeld = false;
    }
    state.cfg = config;
    state.processor.setConfig(config);
    state.processor.reset();
    updateConnectionState(&state);
}

MouseInputManager::DeckStatus MouseInputManager::deckStatus(int deck) const {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return {};
    }
    const DeckState& state = m_decks[deck];
    DeckStatus status = state.status;
    if (state.sinceMovement.isValid()) {
        status.msSinceMovement = state.sinceMovement.elapsed();
    }
    return status;
}

QString MouseInputManager::lastError() const {
    return m_lastError;
}

bool MouseInputManager::startCalibration(int deck,
        const std::string& deviceId,
        MouseAxis axis,
        double angleDegrees) {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return false;
    }
    if (!m_running || deviceId.empty() || angleDegrees <= 0.0 || angleDegrees > 3600.0) {
        return false;
    }
    DeckState& state = m_decks[deck];
    state.calibration = std::make_unique<MouseCalibration>(
            deviceId, axis, angleDegrees, state.cfg.countsPerRevolution);
    state.calibration->start();
    updateTouchState(&state);
    state.pendingUnits = 0.0;
    return true;
}

CalibrationSnapshot MouseInputManager::calibrationSnapshot(int deck) const {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return {};
    }
    const DeckState& state = m_decks[deck];
    return state.calibration ? state.calibration->snapshot() : CalibrationSnapshot{};
}

CalibrationResult MouseInputManager::finishCalibration(int deck) {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return {};
    }
    DeckState& state = m_decks[deck];
    if (!state.calibration) {
        return {};
    }
    const CalibrationSnapshot measured = state.calibration->snapshot();
    const CalibrationResult result = state.calibration->finish();
    state.calibration.reset();
    if (result.valid) {
        // The result is only meaningful for the measured mouse and axis
        MouseJogConfig cfg = state.cfg;
        cfg.deviceId = measured.deviceId;
        cfg.axis = measured.axis;
        cfg.countsPerRevolution = result.countsPerRevolution;
        cfg.calibrated = true;
        cfg.calibrationAngle = result.angleDegrees;
        setConfig(deck, cfg);
        saveConfig();
    }
    return result;
}

void MouseInputManager::cancelCalibration(int deck) {
    VERIFY_OR_DEBUG_ASSERT(isValidDeck(deck)) {
        return;
    }
    m_decks[deck].calibration.reset();
}

void MouseInputManager::onRawInput(const RawMouseEvent& event) {
    const std::lock_guard lock(m_queueMutex);
    m_pendingEvents.push_back(event);
}

void MouseInputManager::onDevicesChanged(const std::vector<MouseDeviceInfo>& devices) {
    const std::lock_guard lock(m_queueMutex);
    m_pendingDevices = devices;
}

void MouseInputManager::onBackendError(const std::string& message) {
    const std::lock_guard lock(m_queueMutex);
    m_pendingError = message;
}

void MouseInputManager::onTick() {
    process(static_cast<double>(m_tickElapsed.nsecsElapsed()) / 1e9);
    m_tickElapsed.start();
}

void MouseInputManager::process(double elapsedSeconds) {
    drainQueue();
    for (DeckState& state : m_decks) {
        updateTouchState(&state);
        if (state.status.touchHeld) {
            updateScratch(&state, elapsedSeconds);
        } else {
            updateJog(&state, elapsedSeconds);
        }
    }
}

void MouseInputManager::drainQueue() {
    std::vector<RawMouseEvent> events;
    std::optional<std::vector<MouseDeviceInfo>> devices;
    std::optional<std::string> error;
    {
        const std::lock_guard lock(m_queueMutex);
        events.swap(m_pendingEvents);
        devices.swap(m_pendingDevices);
        error.swap(m_pendingError);
    }

    for (const RawMouseEvent& event : events) {
        processEvent(event);
    }
    if (devices) {
        m_devices = std::move(*devices);
        for (DeckState& state : m_decks) {
            updateConnectionState(&state);
        }
        emit devicesChanged();
    }
    if (error) {
        m_lastError = QString::fromStdString(*error);
        qWarning() << "MouseInputManager:" << m_lastError;
        emit errorOccurred(m_lastError);
    }
}

void MouseInputManager::processEvent(const RawMouseEvent& event) {
    if (event.deviceId.empty()) {
        return;
    }
    for (DeckState& state : m_decks) {
        if (state.calibration) {
            // Calibrating must not disturb playback
            if (state.calibration->deviceId() == event.deviceId) {
                state.calibration->addDelta(event.dx, event.dy);
            }
            continue;
        }
        if (!state.cfg.enabled || state.cfg.deviceId != event.deviceId) {
            continue;
        }

        if (state.cfg.mouseButtonTouch) {
            if (event.buttonFlags & kButtonLeftDown) {
                state.mouseButtonHeld = true;
            }
            if (event.buttonFlags & kButtonLeftUp) {
                state.mouseButtonHeld = false;
            }
        }
        // Do this before applying the movement, which may be part of the
        // same report.
        updateTouchState(&state);

        const JogProcessResult result = state.processor.process(
                event.dx, event.dy, event.timestampNs);
        if (!result.accepted) {
            continue;
        }
        if (m_pShiftControl->toBool() && !state.shiftTouch) {
            state.shiftUnits += result.outputUnits;
            if (std::abs(state.shiftUnits) >= kShiftTouchDegrees) {
                state.shiftTouch = true;
                updateTouchState(&state);
            }
        }
        state.pendingUnits += result.outputUnits;
        state.status.lastOutputUnits = result.outputUnits;
        state.sinceMovement.start();
    }
}

void MouseInputManager::updateConnectionState(DeckState* pState) {
    pState->status.deviceConnected = std::any_of(m_devices.cbegin(),
            m_devices.cend(),
            [pState](const MouseDeviceInfo& device) {
                return device.id == pState->cfg.deviceId;
            });
    if (!pState->status.deviceConnected) {
        // We may never see the button being released
        pState->mouseButtonHeld = false;
        pState->pendingUnits = 0.0;
    }
    updateTouchState(pState);
}

void MouseInputManager::updateTouchState(DeckState* pState) {
    // Without a usable mouse, touching would only freeze the deck
    const bool usable = pState->cfg.enabled &&
            pState->status.deviceConnected && !pState->calibration;
    if (!usable || !m_pShiftControl->toBool()) {
        pState->shiftTouch = false;
        pState->shiftUnits = 0.0;
    }
    const bool touched = usable &&
            (pState->pTouchControl->toBool() || pState->mouseButtonHeld ||
                    pState->shiftTouch);
    if (touched == pState->status.touchHeld) {
        return;
    }
    pState->status.touchHeld = touched;
    pState->pendingUnits = 0.0;
    pState->status.scratchRate = 0.0;

    if (touched) {
        // Start from the current speed like a hand grabbing a spinning record
        double rate = 0.0;
        if (pState->pPlay->toBool()) {
            rate = pState->pRateRatio->get();
            if (pState->pReverse->toBool()) {
                rate = -rate;
            }
        }
        pState->scratchFilter.init(
                kScratchFilterDt, rate, kScratchAlpha, kScratchBeta);
        pState->scratchSeconds = 0.0;
        pState->status.scratchRate = rate;
        pState->pScratch2->set(rate);
        pState->pScratch2Enable->set(1.0);
    } else {
        pState->pScratch2Enable->set(0.0);
        pState->pScratch2->set(0.0);
    }
}

void MouseInputManager::updateScratch(DeckState* pState, double elapsedSeconds) {
    // Timers are not exact, so feed the filter as many steps as time has
    // passed. Carry the remainder, otherwise the filter's clock would deviate
    // from the engine's and the track would move too far or not far enough.
    pState->scratchSeconds += elapsedSeconds;
    const int steps = static_cast<int>(std::min<double>(
            pState->scratchSeconds / kScratchFilterDt, kMaxScratchFilterSteps));
    if (steps < 1) {
        return;
    }
    pState->scratchSeconds = steps == kMaxScratchFilterSteps
            ? 0.0
            : pState->scratchSeconds - steps * kScratchFilterDt;
    const double movedSeconds =
            pState->pendingUnits / kDegreesPerSecondAtNormalSpeed;
    pState->pendingUnits = 0.0;
    for (int i = 0; i < steps; ++i) {
        pState->scratchFilter.observation(movedSeconds / steps);
    }
    double rate = pState->scratchFilter.predictedVelocity();
    if (std::abs(rate) < kScratchRateEpsilon) {
        rate = 0.0;
    }
    pState->status.scratchRate = rate;
    pState->pScratch2->set(rate);
}

void MouseInputManager::updateJog(DeckState* pState, double elapsedSeconds) {
    if (pState->pendingUnits == 0.0) {
        return;
    }
    // The engine resets 'jog' after using it. Keep collecting until then
    // instead of overwriting a value that was not used yet.
    if (pState->pJog->get() != 0.0) {
        pState->jogStalledSeconds += elapsedSeconds;
        if (pState->jogStalledSeconds > kJogStallTimeoutSeconds) {
            pState->pendingUnits = 0.0;
            pState->pJog->set(0.0);
            pState->jogStalledSeconds = 0.0;
        }
        return;
    }
    pState->jogStalledSeconds = 0.0;
    pState->pJog->set(pState->pendingUnits);
    pState->pendingUnits = 0.0;
}

} // namespace zenith::mouse
