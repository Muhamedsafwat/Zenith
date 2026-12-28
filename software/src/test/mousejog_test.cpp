#include <gtest/gtest.h>

#include <cmath>
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

#include "control/controlobject.h"
#include "effects/backends/effectsbackendmanager.h"
#include "effects/effectchain.h"
#include "effects/effectslot.h"
#include "effects/effectsmanager.h"
#include "input/mouse/mousecalibration.h"
#include "input/mouse/mouseinputmanager.h"
#include "input/mouse/mousejogprocessor.h"
#include "input/mouse/mousejogtypes.h"
#include "input/padmodecontrols.h"
#include "preferences/dialog/dlgprefmousejog.h"
#include "test/mixxxtest.h"
#include "test/signalpathtest.h"
#include "util/translations.h"

namespace {

using namespace zenith::mouse;

TEST(ApplicationNameTranslator, ReplacesOnlyTheApplicationName) {
    const mixxx::ApplicationNameTranslator translator;
    const auto translate = [&](const char* context, const char* text) {
        return translator.translate(context, text, nullptr, -1);
    };
    EXPECT_EQ(QStringLiteral("Quit ZENITH DJ"), translate("WMainMenuBar", "Quit Mixxx"));
    // An empty text means that the source text is used
    EXPECT_TRUE(translate("WMainMenuBar", "Mixxx Manual").isEmpty());
    EXPECT_TRUE(translate("DlgAbout", "Mixxx").isEmpty());
    EXPECT_TRUE(translate("WMainMenuBar", "Quit").isEmpty());
}

TEST(MouseJogTypes, SelectAxisValue) {
    EXPECT_EQ(selectAxisValue(12, -5, MouseAxis::X), 12);
    EXPECT_EQ(selectAxisValue(12, -5, MouseAxis::Y), -5);
    EXPECT_EQ(selectAxisValue(3, 4, MouseAxis::Combined), 5);
    // The sign comes from the dominant axis, as in CalibrationEngine.CombineAxes.
    EXPECT_EQ(selectAxisValue(-3, 4, MouseAxis::Combined), 5);
    EXPECT_EQ(selectAxisValue(-4, 3, MouseAxis::Combined), -5);
    EXPECT_EQ(selectAxisValue(0, 0, MouseAxis::Combined), 0);
    // Sub-pixel combined magnitude must still report one count.
    EXPECT_EQ(selectAxisValue(0, -1, MouseAxis::Combined), -1);
}

TEST(MouseJogProcessor, CountsPerRevolutionAndSensitivity) {
    MouseJogConfig config;
    config.countsPerRevolution = 3600.0;
    config.sensitivity = 1.0;
    MouseJogProcessor processor(config);

    // 90 counts at 3600 counts/rev = 9 degrees.
    const auto result = processor.process(90, 0, 1'000'000'000);
    EXPECT_TRUE(result.accepted);
    EXPECT_EQ(result.rawCounts, 90);
    EXPECT_NEAR(result.rotationDegrees, 9.0, 1e-9);
    EXPECT_NEAR(result.outputUnits, 9.0, 1e-9);

    config.sensitivity = 2.0;
    processor.setConfig(config);
    const auto doubled = processor.process(90, 0, 1'020'000'000);
    EXPECT_NEAR(doubled.outputUnits, 18.0, 1e-9);
}

TEST(MouseJogProcessor, InvertDirectionAndOutputGain) {
    MouseJogConfig config;
    config.countsPerRevolution = 3600.0;
    config.invertDirection = true;
    config.outputGain = 0.5;
    MouseJogProcessor processor(config);

    const auto result = processor.process(-36, 0, 1'000'000'000);
    EXPECT_NEAR(result.rotationDegrees, -3.6, 1e-9);
    EXPECT_NEAR(result.outputUnits, -3.6 * -1.0 * 0.5, 1e-9);
}

TEST(MouseJogProcessor, DeadZoneCarriesSlowMovementWithoutLoss) {
    MouseJogConfig config;
    config.countsPerRevolution = 3600.0;
    config.deadZoneCounts = 10;
    MouseJogProcessor processor(config);

    // Five 2-count reports accumulate to 10 and are emitted, not discarded.
    for (int i = 0; i < 4; ++i) {
        EXPECT_FALSE(processor.process(2, 0, i * 1'000'000).accepted);
    }
    const auto result = processor.process(2, 0, 4'000'000);
    EXPECT_TRUE(result.accepted);
    EXPECT_EQ(result.rawCounts, 10);
    EXPECT_NEAR(result.rotationDegrees, 1.0, 1e-9);
}

TEST(MouseJogProcessor, DeadZoneResetsCarryOnDirectionChange) {
    MouseJogConfig config;
    config.deadZoneCounts = 10;
    MouseJogProcessor processor(config);

    EXPECT_FALSE(processor.process(6, 0, 0).accepted);
    EXPECT_FALSE(processor.process(-6, 0, 1'000'000).accepted);
    EXPECT_TRUE(processor.process(-6, 0, 2'000'000).accepted);
}

TEST(MouseJogProcessor, SmoothingReducesAbruptMovement) {
    MouseJogConfig config;
    config.smoothing = 0.5;
    MouseJogProcessor processor(config);

    // Reference semantics: higher smoothing = heavier smoothing (0 = off).
    const auto first = processor.process(100, 0, 0);
    EXPECT_NEAR(first.smoothedCounts, 50.0, 1e-9);
    const auto second = processor.process(100, 0, 1'000'000);
    EXPECT_NEAR(second.smoothedCounts, 75.0, 1e-9);
}

TEST(MouseJogProcessor, ResponseCurveAndAcceleration) {
    MouseJogConfig linear;
    linear.countsPerRevolution = 3600.0;
    MouseJogProcessor linearProcessor(linear);

    MouseJogConfig soft = linear;
    soft.curve = ResponseCurve::Soft;
    MouseJogProcessor softProcessor(soft);

    MouseJogConfig sharp = linear;
    sharp.curve = ResponseCurve::Sharp;
    sharp.acceleration = 2.0;
    MouseJogProcessor sharpProcessor(sharp);

    // Slow move: soft curve boosts small deltas, sharp curve attenuates them.
    const auto slowLinear = linearProcessor.process(1, 0, 0);
    const auto slowSoft = softProcessor.process(1, 0, 0);
    const auto slowSharp = sharpProcessor.process(1, 0, 0);
    EXPECT_GT(slowSoft.outputUnits, slowLinear.outputUnits);
    EXPECT_LT(slowSharp.outputUnits, slowLinear.outputUnits);
    // 60 counts in 1 second at 3600 cpr = 1 RPM.
    EXPECT_NEAR(sharpProcessor.process(60, 0, 1'000'000'000).instantaneousRpm,
            1.0, 1e-6);

    // 1000 counts in 10 ms = 1666.7 RPM -> acceleration is capped at 4.
    const auto fastLinear = linearProcessor.process(1000, 0, 1'010'000'000);
    const auto fastSharp = sharpProcessor.process(1000, 0, 1'010'000'000);
    EXPECT_GT(fastSharp.outputUnits / fastLinear.outputUnits, 1.0);
    EXPECT_GT(fastSharp.instantaneousRpm, 1000.0);
}

TEST(MouseJogProcessor, DecksAreIndependent) {
    MouseJogConfig leftConfig;
    leftConfig.countsPerRevolution = 3600.0;
    MouseJogConfig rightConfig = leftConfig;
    rightConfig.sensitivity = 3.0;
    rightConfig.invertDirection = true;

    MouseJogProcessor left(leftConfig);
    MouseJogProcessor right(rightConfig);

    const auto leftResult = left.process(36, 0, 0);
    const auto rightResult = right.process(36, 0, 0);
    EXPECT_NEAR(leftResult.outputUnits, 3.6, 1e-9);
    EXPECT_NEAR(rightResult.outputUnits, -10.8, 1e-9);
}

TEST(MouseCalibration, MeasuresCountsPerRevolution) {
    MouseCalibration calibration("mouse-a", MouseAxis::X, 90.0, 3600.0);
    calibration.start();
    for (int i = 0; i < 10; ++i) {
        calibration.addDelta(10, 0);
    }

    const auto snapshot = calibration.snapshot();
    EXPECT_TRUE(snapshot.active);
    EXPECT_EQ(snapshot.eventCount, 10);
    EXPECT_DOUBLE_EQ(snapshot.totalAbsoluteCounts, 100.0);
    EXPECT_NEAR(snapshot.estimatedCountsPerRevolution, 400.0, 1e-9);
    EXPECT_NEAR(snapshot.progressFraction, 100.0 / 900.0, 1e-9);

    const auto result = calibration.finish();
    EXPECT_TRUE(result.valid);
    EXPECT_NEAR(result.countsPerRevolution, 400.0, 1e-9);
    EXPECT_TRUE(result.warnings.empty());
    EXPECT_TRUE(result.errors.empty());
}

TEST(MouseCalibration, RejectsNoMovementAndWarnsOnReversal) {
    MouseCalibration empty("mouse-a", MouseAxis::X, 360.0, 3600.0);
    empty.start();
    const auto emptyResult = empty.finish();
    EXPECT_FALSE(emptyResult.valid);
    EXPECT_FALSE(emptyResult.errors.empty());

    MouseCalibration reversing("mouse-a", MouseAxis::X, 360.0, 3600.0);
    reversing.start();
    for (int i = 0; i < 30; ++i) {
        reversing.addDelta(20, 0);
        reversing.addDelta(-20, 0);
    }
    const auto reverseResult = reversing.finish();
    EXPECT_TRUE(reverseResult.valid);
    EXPECT_FALSE(reverseResult.warnings.empty());
}

TEST(MouseCalibration, CombinesAxesWhenRequested) {
    MouseCalibration calibration("mouse-b", MouseAxis::Combined, 180.0, 3600.0);
    calibration.start();
    for (int i = 0; i < 10; ++i) {
        calibration.addDelta(3, 4);
    }
    const auto result = calibration.finish();
    EXPECT_TRUE(result.valid);
    EXPECT_DOUBLE_EQ(result.totalAbsoluteCounts, 50.0);
    EXPECT_NEAR(result.countsPerRevolution, 100.0, 1e-9);
    EXPECT_TRUE(result.warnings.empty()); // Warning threshold is strictly < 100.

    MouseCalibration lowCpr("mouse-b", MouseAxis::X, 180.0, 3600.0);
    lowCpr.start();
    for (int i = 0; i < 5; ++i) {
        lowCpr.addDelta(5, 0);
    }
    const auto lowResult = lowCpr.finish();
    EXPECT_TRUE(lowResult.valid);
    EXPECT_NEAR(lowResult.countsPerRevolution, 50.0, 1e-9);
    EXPECT_FALSE(lowResult.warnings.empty());
}

/// Simulates two mice
class FakeBackend final : public MouseInputBackend {
  public:
    bool start() override {
        return !m_fail;
    }
    void stop() override {
    }
    std::vector<MouseDeviceInfo> refreshDevices() override {
        return m_devices;
    }
    std::vector<MouseDeviceInfo> devices() const override {
        return m_devices;
    }
    std::string lastError() const override {
        return m_fail ? "simulated failure" : "";
    }

    void setDevices(const std::vector<std::string>& ids) {
        m_devices.clear();
        for (const std::string& id : ids) {
            MouseDeviceInfo info;
            info.id = id;
            info.displayName = id;
            m_devices.push_back(info);
        }
        emitDevices(m_devices);
    }
    void move(const std::string& id, int dx, uint16_t buttons = 0) {
        m_timestampNs += 1'000'000;
        emitInput(RawMouseEvent{id, dx, 0, buttons, m_timestampNs});
    }

    bool m_fail = false;

  private:
    std::vector<MouseDeviceInfo> m_devices;
    int64_t m_timestampNs = 0;
};

/// Runs the manager against the real engine
class MouseInputManagerTest : public SignalPathTest {
  protected:
    static constexpr int kLeft = MouseInputManager::kLeftDeck;
    static constexpr int kRight = MouseInputManager::kRightDeck;

    void SetUp() override {
        SignalPathTest::SetUp();
        auto pBackend = std::make_unique<FakeBackend>();
        m_pBackend = pBackend.get();
        m_pBackend->setDevices({"mouse-a", "mouse-b"});
        m_pManager = std::make_unique<MouseInputManager>(
                config(), std::move(pBackend));
        assign(kLeft, "mouse-a");
        assign(kRight, "mouse-b");
        ASSERT_TRUE(m_pManager->start());
    }

    void TearDown() override {
        m_pManager.reset();
        SignalPathTest::TearDown();
    }

    void assign(int deck, const std::string& id) {
        MouseJogConfig cfg = m_pManager->config(deck);
        cfg.deviceId = id;
        cfg.countsPerRevolution = 3600.0;
        m_pManager->setConfig(deck, cfg);
    }

    static double get(const QString& group, const QString& item) {
        return ControlObject::get(ConfigKey(group, item));
    }
    static void set(const QString& group, const QString& item, double value) {
        ControlObject::set(ConfigKey(group, item), value);
    }
    static void setTouch(const QString& item, bool touched) {
        set(QStringLiteral("[ZenithJog]"), item, touched ? 1.0 : 0.0);
    }

    double bufferSeconds() const {
        return kProcessBufferSize / 2 / get(QStringLiteral("[App]"), QStringLiteral("samplerate"));
    }

    /// One audio buffer, with mouse input being processed at the same pace
    void processBuffer() {
        m_pManager->process(bufferSeconds());
        ProcessBuffer();
    }

    static double frames(EngineDeck* pDeck) {
        return pDeck->getEngineBuffer()->getExactPlayPos().value();
    }

    FakeBackend* m_pBackend = nullptr;
    std::unique_ptr<MouseInputManager> m_pManager;
};

TEST_F(MouseInputManagerTest, ShiftTouchesOnlyTheDeckBeingTurned) {
    setTouch(QStringLiteral("shift"), true);
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).touchHeld);
    EXPECT_FALSE(m_pManager->deckStatus(kRight).touchHeld);

    m_pBackend->move("mouse-a", 50);
    // Vibration: 0.5 degrees back and forth
    for (int i = 0; i < 20; ++i) {
        m_pBackend->move("mouse-b", i % 2 == 0 ? 5 : -5);
    }
    m_pManager->process(0.004);
    EXPECT_TRUE(m_pManager->deckStatus(kLeft).touchHeld);
    EXPECT_FALSE(m_pManager->deckStatus(kRight).touchHeld);
    EXPECT_GT(get(m_sGroup1, "scratch2"), 0.0);

    // Stays touched while the wheel rests, until SHIFT is released
    m_pManager->process(0.5);
    EXPECT_TRUE(m_pManager->deckStatus(kLeft).touchHeld);
    setTouch(QStringLiteral("shift"), false);
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).touchHeld);
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));

    // Without SHIFT the same movement doesn't touch
    m_pBackend->move("mouse-a", 50);
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).touchHeld);
}

TEST_F(MouseInputManagerTest, EffectBeatControlFollowsTiming) {
    const QString slotGroup = QStringLiteral("[EffectRack1_EffectUnit1_Effect1]");
    m_pEffectsManager->setup();
    const auto pSlot = m_pEffectsManager->getStandardEffectChain(0)->getEffectSlot(0);
    const auto load = [&](const QString& id) {
        pSlot->loadEffectWithDefaults(
                m_pEffectsManager->getBackendManager()->getManifest(
                        id, EffectBackendType::BuiltIn));
    };
    const auto knob = [&](int number) {
        return ControlObject::getControl(ConfigKey(
                slotGroup, QStringLiteral("parameter%1").arg(number)));
    };

    load(QStringLiteral("org.mixxx.effects.echo"));
    ASSERT_TRUE(pSlot->isLoaded());
    EXPECT_NEAR(knob(1)->getParameter(), get(slotGroup, "beat"), 1e-6);
    set(slotGroup, "beat", 0.8);
    EXPECT_NEAR(0.8, knob(1)->getParameter(), 1e-6);
    ControlObject::set(ConfigKey(slotGroup, "parameter1"), 0.5);
    EXPECT_NEAR(knob(1)->getParameter(), get(slotGroup, "beat"), 1e-6);

    // An effect without timing: controls the main knob and what is linked to it
    load(QStringLiteral("org.mixxx.effects.bitcrusher"));
    ASSERT_TRUE(pSlot->isLoaded());
    set(slotGroup, "beat", 0.2);
    EXPECT_NEAR(0.2, get(slotGroup, "meta"), 1e-6);
    const double before1 = knob(1)->getParameter();
    const double before2 = knob(2)->getParameter();
    set(slotGroup, "beat", 0.9);
    EXPECT_NEAR(0.9, get(slotGroup, "beat"), 1e-6);
    EXPECT_TRUE(knob(1)->getParameter() != before1 ||
            knob(2)->getParameter() != before2);
}

TEST_F(MouseInputManagerTest, PadModesExcludeEachOther) {
    const zenith::PadModeControls controls;
    const QString group = QStringLiteral("[ZenithPads]");
    EXPECT_EQ(1.0, get(group, "left_hotcues"));
    EXPECT_EQ(0.0, get(group, "left_loops"));
    set(group, "left_loops", 1.0);
    set(group, "left_loops", 0.0); // button released
    EXPECT_EQ(0.0, get(group, "left_hotcues"));
    EXPECT_EQ(1.0, get(group, "left_loops"));
    EXPECT_EQ(1.0, get(group, "right_hotcues"));
}

TEST_F(MouseInputManagerTest, NormalModeBendsTemporarily) {
    set(m_sGroup1, "play", 1.0);
    set(m_sGroup2, "play", 1.0);
    processBuffer();
    const double rate = get(m_sGroup1, "rate");

    // Compare against deck 2, which plays the same track at normal speed
    const auto lead = [this]() { return frames(m_pChannel1) - frames(m_pChannel2); };
    const double leadBefore = lead();
    for (int i = 0; i < 10; ++i) {
        m_pBackend->move("mouse-a", 50);
        processBuffer();
    }
    // Let the engine's jog filter run empty
    for (int i = 0; i < 30; ++i) {
        processBuffer();
    }
    const double leadForward = lead();
    // 50 degrees in total. The engine adds 1/10 of the jog value to the rate
    // for the duration of one buffer. Allow for rounding to frames.
    const double expected = 50 * 0.1 * kProcessBufferSize / 2;
    const double tolerance = expected * 0.005;
    EXPECT_NEAR(leadBefore + expected, leadForward, tolerance);

    // Back at the original speed
    for (int i = 0; i < 10; ++i) {
        processBuffer();
    }
    EXPECT_NEAR(leadForward, lead(), 1.0);

    for (int i = 0; i < 10; ++i) {
        m_pBackend->move("mouse-a", -50);
        processBuffer();
    }
    for (int i = 0; i < 30; ++i) {
        processBuffer();
    }
    EXPECT_NEAR(leadBefore, lead(), tolerance);

    EXPECT_EQ(rate, get(m_sGroup1, "rate"));
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
}

TEST_F(MouseInputManagerTest, NormalModeKeepsMovementUntilEngineUsedIt) {
    // Several updates per audio buffer
    for (int i = 0; i < 5; ++i) {
        m_pBackend->move("mouse-a", 10); // 1 degree
        m_pManager->process(0.004);
    }
    double total = get(m_sGroup1, "jog");
    ProcessBuffer();
    EXPECT_EQ(0.0, get(m_sGroup1, "jog"));
    m_pManager->process(0.004);
    total += get(m_sGroup1, "jog");
    EXPECT_NEAR(5.0, total, 1e-9);
}

TEST_F(MouseInputManagerTest, TouchMovesTrackPositionWithoutLoss) {
    // Start inside of the track to be able to move backwards
    set(m_sGroup1, "playposition", 0.5);
    processBuffer();
    processBuffer();
    const double start = frames(m_pChannel1);

    setTouch("left_touch", true);
    processBuffer();
    EXPECT_EQ(1.0, get(m_sGroup1, "scratch2_enable"));
    EXPECT_TRUE(m_pManager->deckStatus(kLeft).touchHeld);

    // 1/10 revolution in unequal steps, partially many events per buffer.
    // At 33 1/3 rpm this is 0.18 s.
    for (int i = 0; i < 6; ++i) {
        for (int j = 0; j < 10 * (i % 2 + 1); ++j) {
            m_pBackend->move("mouse-a", 4);
        }
        processBuffer();
    }
    ASSERT_EQ(6 * 60, 360);
    for (int i = 0; i < 100; ++i) {
        processBuffer();
    }
    const double sampleRate = get(m_sGroup1, "track_samplerate");
    const double expected = 0.18 * sampleRate;
    const double moved = frames(m_pChannel1) - start;
    EXPECT_NEAR(expected, moved, expected * 0.005);
    // Holding the wheel stops the track
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2"));

    // Back to where we started
    for (int i = 0; i < 9; ++i) {
        m_pBackend->move("mouse-a", -40);
        processBuffer();
    }
    for (int i = 0; i < 100; ++i) {
        processBuffer();
    }
    EXPECT_NEAR(start, frames(m_pChannel1), expected * 0.005);
}

TEST_F(MouseInputManagerTest, TouchIsMomentary) {
    set(m_sGroup1, "play", 1.0);
    processBuffer();

    setTouch("left_touch", true);
    for (int i = 0; i < 100; ++i) {
        processBuffer();
    }
    const double held = frames(m_pChannel1);
    processBuffer();
    EXPECT_NEAR(held, frames(m_pChannel1), 1.0);

    setTouch("left_touch", false);
    processBuffer();
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
    processBuffer();
    const double released = frames(m_pChannel1);
    processBuffer();
    EXPECT_GT(frames(m_pChannel1), released);
}

TEST_F(MouseInputManagerTest, MouseButtonActsAsTouch) {
    m_pBackend->move("mouse-a", 0, kButtonLeftDown);
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).touchHeld);
    m_pBackend->move("mouse-a", 0, kButtonLeftUp);

    MouseJogConfig cfg = m_pManager->config(kLeft);
    cfg.mouseButtonTouch = true;
    m_pManager->setConfig(kLeft, cfg);
    m_pBackend->move("mouse-a", 0, kButtonLeftDown);
    m_pManager->process(0.004);
    EXPECT_TRUE(m_pManager->deckStatus(kLeft).touchHeld);
    EXPECT_FALSE(m_pManager->deckStatus(kRight).touchHeld);
    m_pBackend->move("mouse-a", 0, kButtonLeftUp);
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).touchHeld);
}

TEST_F(MouseInputManagerTest, DecksDoNotInfluenceEachOther) {
    m_pBackend->move("mouse-a", 100);
    m_pBackend->move("mouse-c", 100);
    m_pManager->process(0.004);
    EXPECT_NEAR(10.0, get(m_sGroup1, "jog"), 1e-9);
    EXPECT_EQ(0.0, get(m_sGroup2, "jog"));
    ProcessBuffer();

    setTouch("right_touch", true);
    m_pBackend->move("mouse-a", 100);
    m_pBackend->move("mouse-b", -100);
    m_pManager->process(0.004);
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
    EXPECT_NEAR(10.0, get(m_sGroup1, "jog"), 1e-9);
    EXPECT_EQ(1.0, get(m_sGroup2, "scratch2_enable"));
    m_pManager->process(0.004);
    EXPECT_LT(get(m_sGroup2, "scratch2"), 0.0);
}

TEST_F(MouseInputManagerTest, DisabledDeckIgnoresMouseAndTouch) {
    MouseJogConfig cfg = m_pManager->config(kLeft);
    cfg.enabled = false;
    m_pManager->setConfig(kLeft, cfg);
    setTouch("left_touch", true);
    m_pBackend->move("mouse-a", 100);
    m_pManager->process(0.004);
    EXPECT_EQ(0.0, get(m_sGroup1, "jog"));
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
}

TEST_F(MouseInputManagerTest, ReconnectingRestoresAssignment) {
    setTouch("left_touch", true);
    m_pManager->process(0.004);
    EXPECT_EQ(1.0, get(m_sGroup1, "scratch2_enable"));

    // Unplugging while touching must not freeze the deck
    m_pBackend->setDevices({"mouse-b"});
    m_pManager->process(0.004);
    EXPECT_FALSE(m_pManager->deckStatus(kLeft).deviceConnected);
    EXPECT_TRUE(m_pManager->deckStatus(kRight).deviceConnected);
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
    setTouch("left_touch", false);

    m_pBackend->setDevices({"mouse-a", "mouse-b"});
    m_pBackend->move("mouse-a", 100);
    m_pManager->process(0.004);
    EXPECT_TRUE(m_pManager->deckStatus(kLeft).deviceConnected);
    EXPECT_NEAR(10.0, get(m_sGroup1, "jog"), 1e-9);
}

TEST_F(MouseInputManagerTest, StoppingReleasesTouch) {
    setTouch("left_touch", true);
    m_pManager->process(0.004);
    EXPECT_EQ(1.0, get(m_sGroup1, "scratch2_enable"));
    m_pManager->stop();
    EXPECT_EQ(0.0, get(m_sGroup1, "scratch2_enable"));
}

TEST_F(MouseInputManagerTest, StartCanBeRetriedAfterFailure) {
    m_pManager->stop();
    m_pBackend->m_fail = true;
    m_pManager->refreshDevices();
    EXPECT_FALSE(m_pManager->isRunning());
    EXPECT_QSTRING_EQ("simulated failure", m_pManager->lastError());
    m_pBackend->m_fail = false;
    m_pManager->refreshDevices();
    EXPECT_TRUE(m_pManager->isRunning());
    EXPECT_TRUE(m_pManager->lastError().isEmpty());
    EXPECT_EQ(2u, m_pManager->devices().size());
}

TEST_F(MouseInputManagerTest, CalibrationEqualizesMiceAndPersists) {
    // The second mouse has twice the resolution
    ASSERT_TRUE(m_pManager->startCalibration(kLeft, "mouse-a", MouseAxis::X, 90.0));
    ASSERT_TRUE(m_pManager->startCalibration(kRight, "mouse-b", MouseAxis::X, 90.0));
    for (int i = 0; i < 10; ++i) {
        m_pBackend->move("mouse-a", 50);
        m_pBackend->move("mouse-b", 100);
    }
    m_pManager->process(0.004);
    // Calibrating doesn't affect playback
    EXPECT_EQ(0.0, get(m_sGroup1, "jog"));
    EXPECT_TRUE(m_pManager->finishCalibration(kLeft).valid);
    EXPECT_TRUE(m_pManager->finishCalibration(kRight).valid);

    m_pBackend->move("mouse-a", 50);
    m_pBackend->move("mouse-b", 100);
    m_pManager->process(0.004);
    EXPECT_NEAR(9.0, get(m_sGroup1, "jog"), 1e-9);
    EXPECT_NEAR(9.0, get(m_sGroup2, "jog"), 1e-9);

    MouseJogConfig cfg = m_pManager->config(kRight);
    cfg.sensitivity = 1.5;
    cfg.invertDirection = true;
    cfg.curve = ResponseCurve::Sharp;
    m_pManager->setConfig(kRight, cfg);
    m_pManager->saveConfig();

    // Restart
    m_pManager.reset();
    saveAndReloadConfig();
    m_pManager = std::make_unique<MouseInputManager>(
            config(), std::make_unique<FakeBackend>());
    EXPECT_DOUBLE_EQ(2000.0, m_pManager->config(kLeft).countsPerRevolution);
    EXPECT_EQ("mouse-a", m_pManager->config(kLeft).deviceId);
    const MouseJogConfig restored = m_pManager->config(kRight);
    EXPECT_EQ("mouse-b", restored.deviceId);
    EXPECT_TRUE(restored.calibrated);
    EXPECT_DOUBLE_EQ(4000.0, restored.countsPerRevolution);
    EXPECT_DOUBLE_EQ(1.5, restored.sensitivity);
    EXPECT_TRUE(restored.invertDirection);
    EXPECT_EQ(ResponseCurve::Sharp, restored.curve);
}

TEST_F(MouseInputManagerTest, PreferencesApplyBothDecks) {
    DlgPrefMouseJog dialog(nullptr, m_pManager.get());
    dialog.slotShow();
    dialog.slotUpdate();
    auto* pLeft = dialog.findChild<QDoubleSpinBox*>(QStringLiteral("sensitivity0"));
    auto* pRight = dialog.findChild<QDoubleSpinBox*>(QStringLiteral("sensitivity1"));
    ASSERT_TRUE(pLeft && pRight);
    pLeft->setValue(2.0);
    pRight->setValue(3.0);

    // Hot-plugging must neither discard edits nor the assignment
    m_pBackend->setDevices({"mouse-a"});
    m_pManager->process(0.004);

    dialog.slotApply();
    EXPECT_DOUBLE_EQ(2.0, m_pManager->config(kLeft).sensitivity);
    EXPECT_DOUBLE_EQ(3.0, m_pManager->config(kRight).sensitivity);
    EXPECT_EQ("mouse-a", m_pManager->config(kLeft).deviceId);
    EXPECT_EQ("mouse-b", m_pManager->config(kRight).deviceId);

    // Resetting must be applied explicitly
    dialog.slotResetToDefaults();
    EXPECT_DOUBLE_EQ(2.0, m_pManager->config(kLeft).sensitivity);
    dialog.slotCancel();
    EXPECT_DOUBLE_EQ(2.0, pLeft->value());
    dialog.slotHide();
}

} // namespace
