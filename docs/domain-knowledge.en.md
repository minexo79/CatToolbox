# Domain knowledge and gotchas

> 中文：[domain-knowledge.md](domain-knowledge.md)

## Apify
- Read the datasets of the last N successful runs, not only the latest, so results from while the PC was off are caught.
- The post ID is `shortCode` when present; without a URL an Instagram post URL is built.
- **Fetch everything before recording "seen"**: recording first and failing midway would silence those posts for ever.
- URLs come from outside data: only absolute http/https are opened.
- Token and post text never go to the log (smoke scans it).

## Storage and security
- Paths come only from `IAppPaths`. `CATTOOLBOX_ROOT` is for test isolation.
- SQLite inside a OneDrive-synced Documents can corrupt; single machine use.
- The token is encrypted with DPAPI CurrentUser; on another PC or account it cannot be decrypted and must be typed again.
- Files are written to a temp file then swapped in; a corrupt file is copied aside, never silently emptied.

## EF Core / SQLite
- `DateTimeOffset` is stored as UTC ticks; enums as text, **except `Priority` as an integer** so it sorts correctly.
- Soft delete is a query filter; trash and get-by-id use `IgnoreQueryFilters()`.
- Search uses `EF.Functions.Like` with `%`, `_`, `\` escaped.
- Always `IDbContextFactory`, one short-lived context per operation.

## WPF / .NET 10
- WPF supports neither AOT nor trimming (`NETSDK1168`).
- ImplicitUsings in WPF projects does not include `System.IO`.
- Closing the last window ends the app, so the main window is created (hidden) at startup.
- `FontFamily` defaults cannot be changed with `OverrideMetadata`; use a resource set on the window.
- The `TextBlock` style in `App.xaml` also reaches text inside library controls; draw icons with FontAwesome's `IconBlock` (which that style does not touch) or they render as boxes. Smoke TC-SMOKE-08 catches this.
- AdonisUI picks background colours by "layer": a card is layer 1 and needs `LayerExtension.IncreaseLayer`, so the controls on it get layer 2 colours instead of blending in. It only looks at logical children, so set it on the control itself, not on a `Border` inside a `ControlTemplate`.
- AdonisUI has no `RepeatButton` style and does not centre cell text vertically; both need our own styles.
- Never set `AdonisWindow.Icon` to null: 1.17.1 throws. Hide the icon with `IconVisibility`.
- Scheduler and messenger events can arrive on a background thread; view models go through `IUiDispatcher`.

## Language
- XAML `ResourceDictionary` instead of .resx so it can be swapped at run time.
- Switching language must not reload lists (it would discard what the user is typing).
- Core exceptions carry only a key, arguments and an English fallback.
- A notification template that is still a default in either language follows the language; a custom one is kept.

## Terms
| Term | Meaning |
|---|---|
| MessageSource | LINE / phone / e-mail / other (editable); a label for marking and filtering |
| Matches list | posts containing a keyword and no exclude word |
| Smoke | the `CatToolBox.App.exe --smoke <file>` end-to-end self check |

## Photo organizer
- MetadataExtractor cannot read MTS/M2TS, so the file creation time is used. The MP4/MOV creation time is taken as UTC; some cameras write local time there (not yet checked with real files).
- Windows gives a copied file a new creation time; moves and copies made by the app keep the source's.
- OpenCV cannot open paths with Chinese characters: use `File.ReadAllBytes` + `Cv2.ImDecode`.
- Sharpness takes the sharpest 10% of blocks, so a shallow depth of field is not punished by its blurred background; scores compare only within one burst.
