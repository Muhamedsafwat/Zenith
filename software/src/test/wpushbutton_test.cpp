#include "widget/wpushbutton.h"

#include <gtest/gtest.h>

#include <QDomDocument>
#include <QTestEventList>
#include <memory>

#include "control/controlpushbutton.h"
#include "skin/legacy/skincontext.h"
#include "test/mixxxtest.h"
#include "util/valuetransformer.h"
#include "widget/controlwidgetconnection.h"
#include "widget/wbasewidget.h"

class WPushButtonTest : public ::testing::Test {
  public:
    // touchShift is needed internally to avoid a DEBUG_ASSERT
    ControlPushButton touchShift = ConfigKey(
            QStringLiteral("[Controls]"), QStringLiteral("touch_shift"));
    ControlPushButton pushControl = ConfigKey(QStringLiteral("[Test]"), QStringLiteral("push"));
    WPushButton pushButton = WPushButton(nullptr,
            mixxx::control::ButtonMode::LongPressLatching,
            mixxx::control::ButtonMode::Push);

    WPushButtonTest() {
        pushControl.setButtonMode(mixxx::control::ButtonMode::LongPressLatching);
        pushButton.setStates(2);
        pushButton.addConnection(
                std::make_unique<ControlParameterWidgetConnection>(
                        &pushButton,
                        pushControl.getKey(),
                        nullptr,
                        ControlParameterWidgetConnection::DIR_FROM_AND_TO_WIDGET,
                        ControlParameterWidgetConnection::EMIT_ON_PRESS_AND_RELEASE),
                WBaseWidget::ConnectionSide::Left);
    }
};

TEST_F(WPushButtonTest, QuickPressNoLatchTest) {
    // This test can be flaky if the event simulator takes too long to deliver
    // the event.
    QTestEventList events;
    events.addMousePress(Qt::LeftButton);
    events.addDelay(100);
    events.addMouseRelease(Qt::LeftButton);

    events.simulate(&pushButton);

    ASSERT_EQ(0.0, pushButton.getControlParameterLeft());
}

TEST_F(WPushButtonTest, LongPressLatchTest) {
    QTestEventList events;
    events.addMousePress(Qt::LeftButton);
    events.addDelay(1000);
    events.addMouseRelease(Qt::LeftButton);

    events.simulate(&pushButton);

    ASSERT_EQ(1.0, pushButton.getControlParameterLeft());
}

class WPushButtonSetupTest : public MixxxTest {
};

TEST_F(WPushButtonSetupTest, LeftClickIsToggleLatchesPushControl) {
    ControlPushButton touchShift(ConfigKey(
            QStringLiteral("[Controls]"), QStringLiteral("touch_shift")));
    ControlPushButton control(ConfigKey(QStringLiteral("[Test]"), QStringLiteral("push")));
    ASSERT_EQ(mixxx::control::ButtonMode::Push, control.getButtonMode());

    const auto clickStates = [&](const QString& option) {
        WPushButton button(nullptr);
        auto pConnection = std::make_unique<ControlParameterWidgetConnection>(
                &button,
                control.getKey(),
                nullptr,
                ControlParameterWidgetConnection::DIR_FROM_AND_TO_WIDGET,
                ControlParameterWidgetConnection::EMIT_DEFAULT);
        button.addConnection(std::move(pConnection), WBaseWidget::ConnectionSide::Left);
        QDomDocument doc;
        doc.setContent(QStringLiteral(
                "<PushButton>%1<NumberStates>2</NumberStates></PushButton>")
                        .arg(option));
        SkinContext context(config(), QString());
        button.setup(doc.documentElement(), context);

        QList<double> values;
        for (int i = 0; i < 2; ++i) {
            QTestEventList press;
            press.addMousePress(Qt::LeftButton);
            press.simulate(&button);
            values << control.get();
            QTestEventList release;
            release.addMouseRelease(Qt::LeftButton);
            release.simulate(&button);
            values << control.get();
        }
        return values;
    };

    EXPECT_EQ((QList<double>{1, 0, 1, 0}), clickStates(QString()));
    EXPECT_EQ((QList<double>{1, 1, 0, 0}),
            clickStates(QStringLiteral("<LeftClickIsToggle>true</LeftClickIsToggle>")));

    // A controller still holds and releases it
    control.setValueFromMidi(MidiOpCode::NoteOn, 127);
    EXPECT_EQ(1.0, control.get());
    control.setValueFromMidi(MidiOpCode::NoteOff, 0);
    EXPECT_EQ(0.0, control.get());
}
