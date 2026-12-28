#pragma once

#include <QCoreApplication>
#include <QLibraryInfo>
#include <QLocale>
#include <QRegularExpression>
#include <QString>
#include <QTranslator>
#include <QtDebug>

#include "preferences/usersettings.h"

namespace mixxx {

/// Shows the name of this application instead of "Mixxx" in the texts of the
/// user interface. Texts about the Mixxx project itself (credits, wiki, manual,
/// older versions) are left alone.
class ApplicationNameTranslator : public QTranslator {
  public:
    using QTranslator::QTranslator;

    bool isEmpty() const override {
        return false;
    }

    QString translate(const char* context,
            const char* sourceText,
            const char* disambiguation,
            int n) const override {
        Q_UNUSED(disambiguation);
        Q_UNUSED(n);
        const QString contextName = QString::fromUtf8(context);
        // The names of the color palettes are stored in the settings
        if (contextName == QStringLiteral("DlgAbout") ||
                contextName == QStringLiteral("CmdlineArgs") ||
                contextName.startsWith(QStringLiteral("PredefinedColor"))) {
            return {};
        }
        QString text = QString::fromUtf8(sourceText);
        if (!text.contains(m_name) || text.contains(m_aboutMixxx)) {
            // Fall back to the source text
            return {};
        }
        return text.replace(m_name, QStringLiteral("ZENITH DJ"));
    }

  private:
    // Not function-local statics: Qt still translates texts, for example SQL
    // errors, while static objects are being destroyed at exit.
    const QRegularExpression m_name{QStringLiteral("\\bMixxx\\b")};
    const QRegularExpression m_aboutMixxx{
            QStringLiteral("wiki|manual|hardware guide|bug tracker|"
                           "mixxx team|mixxx 3|icecast|old mixxx|"
                           "mixxx from v|mixxx versions"),
            QRegularExpression::CaseInsensitiveOption};
};

class Translations {
  public:
    static void initializeTranslations(UserSettingsPointer pConfig,
            QCoreApplication* pApp,
            const QString& cmdlineLocaleString) {
        const QString translationsPath =
                pConfig->getResourcePath() + QStringLiteral("translations/");

        // The user interface is always English, regardless of the language of
        // the system. Another one can only be requested on the command line.
        QLocale::setDefault(cmdlineLocaleString.isEmpty()
                        ? QLocale(QLocale::English, QLocale::UnitedStates)
                        : QLocale(cmdlineLocaleString));
        pApp->installTranslator(new ApplicationNameTranslator(pApp));

        // Constructs a QLocale object initialized with the default locale. If
        // no default locale was set using setDefault(), this locale will be
        // the same as the one returned by system().
        QLocale locale;

        // Do not try to load translations if we're using 'C' locale.
        if (locale.language() == QLocale::C) {
            qDebug() << "Skipping loading of translations because the 'C' locale is used.";
            return;
        }

        // Don't bother loading a translation if the first ui-langauge is
        // English because the interface is already in English. This fixes
        // the case where the user's install of Qt doesn't have an explicit
        // English translation file and the fact that we don't ship a
        // mixxx_en.qm.
        if (locale.language() == QLocale::English &&
                (locale.territory() == QLocale::UnitedStates ||
                        locale.territory() == QLocale::AnyCountry)
        ) {
            qDebug() << "Skipping loading of translations because the locale is 'en' or 'en_US'.";
            return;
        }
        // Load Qt translations for this locale from the system translation
        // path. This is the lowest precedence QTranslator.
        bool qtFound = installTranslations(pApp,
                locale,
                QStringLiteral("qt"),
                QLibraryInfo::path(QLibraryInfo::TranslationsPath),
                false);

        if (!qtFound) {
            // Alternative, load Qt translations for this locale from the Mixxx translations
            // folder.
            installTranslations(pApp, locale, QStringLiteral("qt"), translationsPath, true);
        }

        // Load Mixxx specific translations for this locale from the Mixxx
        // translations folder.
        installTranslations(pApp, locale, QStringLiteral("mixxx"), translationsPath, true);
    }
    Translations() = delete;

  private:
    static bool installTranslations(QCoreApplication* pApp,
            const QLocale& locale,
            const QString& translation,
            const QString& translationsPath,
            bool warnOnFailure) {
        QTranslator* pTranslator = new QTranslator(pApp);
        const bool success = pTranslator->load(
                locale, translation, QStringLiteral("_"), translationsPath);
        if (!success) {
            if (warnOnFailure) {
                qWarning()
                        << "Failed to load" << translation << "translations for locale"
                        << locale.name()
                        << "from" << translationsPath;
            }
            delete pTranslator;
            return false;
        }

        qDebug() << "Loaded" << translation << "translations for locale"
                 << locale.name()
                 << "from" << pTranslator->filePath();
        pApp->installTranslator(pTranslator);
        return true;
    }
};

}  // namespace mixxx
