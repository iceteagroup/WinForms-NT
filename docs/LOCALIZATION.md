# Localization

WinForms-NT shows its built-in texts (message box and task dialog buttons, the managed Open/Save/Folder, Font, Color and
print dialogs, the print preview, the ThreadExceptionDialog, the MDI window list, the collection editors, the form
system menu, the RichTextBox toolbar, the modern controls, the mobile pickers...) in the user interface language of
the user, like Windows Forms on a localized Windows. Applications localize their own forms as with Windows Forms:
`Localizable = true` in the designer, one `.resx` per culture, satellite assemblies.

## How it works

- Every user-visible text of WinForms-NT is a resource string of `src/System.Windows.Forms/Resources/SR.resx`, read
  through the generated `SR` class (`SR.cs`, `tools/gen-sr.py`) with `CultureInfo.CurrentUICulture`.
- The translations are `Resources/SR.<culture>.resx`, compiled into the satellite assemblies
  `<culture>/System.Windows.Forms.resources.dll` (resource name `System.Windows.Forms.Resources.SR.<culture>.resources`).
  The .NET resource fallback applies: `de-AT` uses `de`, `zh-CN` uses `zh-Hans`, a language without translations
  (for example `pt-PT`, `nl`) uses English.
- The satellite assemblies are in the NuGet package (`lib/<tfm>/<culture>/System.Windows.Forms.resources.dll`) and are
  copied next to the application by the build. An application that ships fewer languages sets
  `<SatelliteResourceLanguages>en;de</SatelliteResourceLanguages>`.
- The modern controls read their built-in texts (`ControlText`, `VisualText`) as `NTModern_<key>` resource strings; a
  text set on the control (`EmptyTitle`, `TodayText`...) still wins.
- The macOS backend reads the application menu texts (Hide, Quit, Window...) from the same resources by name
  (`MacText`), without access to the internals.

## Languages

The 13 languages of dotnet/winforms: Czech (`cs`), German (`de`), Spanish (`es`), French (`fr`), Italian (`it`),
Japanese (`ja`), Korean (`ko`), Polish (`pl`), Portuguese (Brazil, `pt-BR`), Russian (`ru`), Turkish (`tr`),
Chinese Simplified (`zh-Hans`) and Chinese Traditional (`zh-Hant`).

| Strings | Count per language | Source |
|---|---|---|
| dotnet/winforms strings (exception messages, accessibility names, designer descriptions, MonthCalendar, PrintPreviewDialog, MDI window list, collection editors...) | 2,369 | the official translations of dotnet/winforms (MIT), from its xlf files at the commit of `tests/System.Windows.Forms.UpstreamTests/upstream-commit.txt`: the SR strings of System.Windows.Forms, System.Windows.Forms.Primitives and System.Windows.Forms.Design, and the form resources of PrintPreviewDialog, mdiwindowdialog, CollectionEditor and StringCollectionEditor (`tools/localization/upstream-map.txt`) |
| WinForms-NT strings (dialogs drawn by WinForms-NT, system menu, tabbed MDI, RichTextBox toolbar, modern controls, the DataRepeater, mobile and macOS texts, platform errors, the accessibility texts of WinForms-NT: scroll bar parts, the role descriptions of TalkBack, the table position and insertion point of VoiceOver hints) | 419 | `Resources/Localization/NT.<culture>.txt`: machine translations (to review), and the translations of Wisej.NET where it has the same texts (de, es, fr, it, pt, tr: 35 modern control texts and 5 file dialog texts) |
| not translated | about 30 | strings of dotnet/winforms without a translation there (System.Private.Windows.Core is not localized upstream) |

An upstream translation is used only when its English source is exactly the English text of our SR.resx: a string that
WinForms-NT changed keeps its English text until it is translated as a WinForms-NT string.

## Tools

```bash
tools/localization/fetch-upstream.sh             # sparse shallow clone of dotnet/winforms (resources and xlf) into
                                                 # artifacts/upstream-winforms-xlf, at the upstream test commit
python3 tools/localization/sr-add.py strings.txt # adds/updates `Name = English text` lines in SR.resx, regenerates SR.cs
python3 tools/localization/import-translations.py --list   # the WinForms-NT strings to translate (Name = English)
python3 tools/localization/import-translations.py --check  # what is missing in Localization/NT.<culture>.txt
python3 tools/localization/import-translations.py          # regenerates Resources/SR.<culture>.resx
```

The generated `SR.<culture>.resx` files are committed (the build does not need the upstream checkout or Python).

### Adding a string

1. Put the English text in SR.resx with `sr-add.py` (WinForms-NT strings start with `NT`, modern control texts with
   `NTModern_`) and use `SR.<Name>` in the code. Reuse a dotnet/winforms string when the text and the meaning are the
   same (it comes with 13 translations).
2. Add `Name = translation` to each `Resources/Localization/NT.<culture>.txt` (under `# source: machine` for a machine
   translation), run `import-translations.py`, build.
3. The pseudo-localization test (below) fails when a dialog shows a text that is not a resource string.

## Review list

Every WinForms-NT translation is marked in the generated resources: `<comment>WinForms-NT: machine translation, needs
review</comment>` or `<comment>WinForms-NT: from Wisej.NET</comment>`. The review list is
`src/System.Windows.Forms/Resources/Localization/NT.<culture>.txt`: 419 strings per language (the 26 accessibility texts are machine translations in their own `# source: machine` block), all machine translated
except the Wisej.NET ones (de, es, fr, it, pt-BR: 40; tr: 39). A reviewer edits the file and runs
`import-translations.py`; reviewed lines can be moved under a `# source: reviewed` line. Points to check first:

- **Mnemonics.** Latin and Cyrillic languages put the `&` on a letter of the word; Japanese, Korean and Chinese append
  the access key in parentheses as Windows does (`はい(&Y)`, `取消`), so the keys stay Latin letters.
- **Message box buttons** follow the localized Windows message box (`&Ja`, `&Nein`, `Abbrechen`, `&Wiederholen`...);
  Italian keeps Windows' `?` for the Help button of the message box.
- **Plurals.** The modern controls have one singular and one plural string (`{0} sample`, `{0} samples`); Czech,
  Polish and Russian use a "label: {0}" form that needs no agreement, Japanese, Korean and Chinese no plural.
- **Choices to confirm:** the Turkish file dialog column texts from Wisej.NET (`Adı`, `Tip`; the date column is a
  machine translation), the German `Bearbeitungsdatum` (Wisej.NET; Windows says `Änderungsdatum`), the Russian font
  sample `AaBbБбФф` (other languages keep `AaBbYyZz`), the long German and French print and color dialog labels
  (the dialogs size their label columns and buttons to the text, but a much longer translation can still be cut).
- **Not translated on purpose:** printer names (`Print to PDF`, `Save as Images`: they are `PrinterSettings.PrinterName`
  values used by code), paper and paper source names (data of the printing backend), file and font names, the
  `{0} × {1}` table size and the KB/dpi units where the language uses the same.

## The user interface language on each platform

`System.Windows.Forms.Platform.PlatformCulture` maps what a platform reports to cultures and applies it to
`CultureInfo.CurrentUICulture` (resources) and `CultureInfo.CurrentCulture` (formats), for the UI thread and the
threads it starts. It never replaces a culture the application set itself (only the culture .NET started with, or one
it applied before), so an application can still force a language in `Main`.

| Platform | User interface language | Formats | Changes while running |
|---|---|---|---|
| Windows (Win32 backend; SDL on Windows) | .NET: the Windows display language (`GetUserDefaultUILanguage`) | .NET: the Windows regional format | `WM_SETTINGCHANGE` "intl": `UserPreferenceChanged(Locale)`, formats refreshed (SDL: `SDL_EVENT_LOCALE_CHANGED`) |
| Linux, FreeBSD (Wayland, X11 and SDL3 backends) | `LANGUAGE` (first known language of the GNU priority list), else `LC_ALL`, `LC_MESSAGES`, `LANG` (.NET alone reads `LC_ALL` and `LANG`) | `LC_ALL`, `LC_TIME`, `LANG` | (environment) |
| macOS (AppKit backend) | when neither `LANG` nor `LC_ALL` is set (an application started from the Finder, where .NET starts invariant): the first of `NSLocale.preferredLanguages` | `NSLocale.currentLocale` (language and region of System Settings) | `NSCurrentLocaleDidChangeNotification`: applied again, then `UserPreferenceChanged(Locale)` |
| iOS | the first of `NSLocale.PreferredLanguages` | `NSLocale.CurrentLocale` | `NSLocale.CurrentLocaleDidChangeNotification`: applied again, then `UserPreferenceChanged(Locale)` |
| Android | the first device language of the configuration (`LocaleList`) | the same | configuration change with other locales: applied again, then `UserPreferenceChanged(Locale)` |

The mapping (POSIX locale names such as `de_DE.UTF-8` or `sr_RS@latin`, BCP 47 tags such as `zh-Hans-CN`, Apple's
`en_US@rg=dezzzz`, Java's legacy `iw`/`in`/`ji`, the `LANGUAGE`/`LC_*` priorities) is unit-tested
(`PlatformCultureTests`). The platform sets the cultures when it starts, which is when the first form is created (or
`Application` first needs the platform): a form whose resources are read before that (a form created before any other
WinForms call) can set `CultureInfo.CurrentUICulture` itself.

Forms already open keep their texts when the language changes at run time (as in Windows Forms: the designer's
resources are applied once, in `InitializeComponent`); the controls that format dates and numbers (DateTimePicker,
MonthCalendar, NumericUpDown) refresh on `UserPreferenceChanged(Locale)`.

## How applications localize

As with Windows Forms on .NET:

1. In the designer, set the form's `Localizable` property to `true` and its `Language`; edit the texts and the layout
   per language. The designer writes `ComponentResourceManager.ApplyResources` calls in `InitializeComponent` and a
   `Form1.<culture>.resx` per language (texts, but also `Location`, `Size`, `RightToLeft`, `RightToLeftLayout`...).
2. Typed values in .resx files (Point, Size, enums) need, in the application project:
   ```xml
   <GenerateResourceUsePreserializedResources>true</GenerateResourceUsePreserializedResources>
   <PackageReference Include="System.Resources.Extensions" Version="9.0.0" />
   ```
3. For right-to-left languages (Arabic, Hebrew, Persian), set `RightToLeft = Yes` and `RightToLeftLayout = true` in the
   culture's resources: WinForms-NT mirrors the form, its chrome and the layout (docs/ARCHITECTURE.md, Right to left).
4. The build produces `<culture>/<App>.resources.dll` satellite assemblies; WinForms-NT's own satellite assemblies come
   from the package.

`tests/System.Windows.Forms.Tests/Localization` is a complete example: `LocalizedForm` with `LocalizedForm.resx`,
`LocalizedForm.de.resx` (German texts and a wider layout) and `LocalizedForm.ar.resx` (Arabic, right to left,
mirrored); `LocalizationTests` shows it in English, German and Arabic and the built-in dialogs in German, and saves
the screenshots `localization-form-en/de/ar.png`, `localization-messagebox-de.png`, `localization-openfiledialog-de.png`,
`localization-printdialog-de.png`, `localization-pagesetupdialog-de.png`, `localization-fontdialog-de.png` and
`localization-colordialog-de.png` under the test output (`bin/Debug/net10.0/screenshots`).

## Tests

- **Pseudo-localization** (`PseudoLocalizationTests`): a resource manager put in place of SR's wraps every resource
  string in `⟦ ⟧`; the test opens the message box (all button sets, help button), the task dialog (all standard buttons,
  expander), the Open, Save and Folder dialogs, the Font dialog (effects, color, apply, help), the Color dialog (full
  open), the Print and Page Setup dialogs, the print preview, the ThreadExceptionDialog, the MDI window list, the
  collection and string collection editors, the form system menu and the RichTextBox toolbar, and fails on any visible
  text with letters that is not wrapped (data such as font and printer names excepted).
- **Translations:** `CalendarTests.TodayLabel_FollowsTheUICulture` (the upstream translations in eight languages),
  `LocalizationTests` (end to end, above).
- The tests of the repository run with the `en-US` user interface culture whatever the machine language
  (`HeadlessTest`); the upstream tests too (`Shims/EnglishUICulture.cs`: the expected texts of dotnet/winforms are the
  English ones; they pass with `LANG=de_DE.UTF-8`).

## Left out

- Exception messages of the WinForms-NT-only APIs (`Device.*`, the backends) stay English, as developer-facing texts;
  the dotnet/winforms exception messages are translated (upstream translations).
- The WebBrowser placeholder text shown when no web engine exists (`WebBrowser.NTNoEngineText`) is still English: its
  file belongs to the web view work and will move to SR.resx with it.
- The SDL backend on macOS does not read the macOS preferred languages (the AppKit backend, the default on macOS,
  does); with SDL, set `LANG`.
