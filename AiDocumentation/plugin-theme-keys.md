# Resource keys plugins may use

Editor views live in their own assemblies but are shown inside the host's window, so a `{StaticResource}` or
`{DynamicResource}` that the view doesn't define itself resolves against the host's `App.xaml`. Only the keys
listed here are part of that contract. Anything else in the host's theme files can be renamed or removed without
notice; if a plugin needs it, copy it into the plugin's own resources or ask for it to be added here.

## Where the keys come from

`AssetEditor/App.xaml` merges, in this order:

| # | Dictionary | Holds |
|---|---|---|
| 0 | `AssetEditor/Themes/ColourDictionaries/DarkTheme.xaml` (or `LightTheme.xaml`) | `AColour.*` colours and `ABrush.*` brushes |
| 1 | `AssetEditor/Themes/ControlColours.xaml` | Per-control brushes, `<Control>.<State>.<Part>` |
| 2 | `AssetEditor/Themes/Controls.xaml` | Implicit styles for every standard control, plus named styles |
| 3 | `Shared.Ui/Common/ValueConverters/CommonConverters.xaml` | App-wide converters |

`ThemesController` swaps dictionaries 0–2 by index when it applies the user's theme, so new host dictionaries go
after them. Implicit styles (a plain `<Button>`, `<TreeView>`, `<DataGrid>` and so on) need no key: a plugin's
controls get the app's look by default.

Use `DynamicResource` for brushes, so a view follows the theme the host applies.

## Converters (Shared.Ui, `CommonConverters.xaml`)

Shipped in Shared.Ui, so a test or a standalone window can merge the dictionary itself
(`/Shared.Ui;component/Common/ValueConverters/CommonConverters.xaml`). `CommonConvertersTests` pins the keys.

| Key | Does |
|---|---|
| `BoolToCollapsedConverter` | true → Visible, false → Collapsed |
| `BoolToHiddenConverter` | true → Visible, false → Hidden |
| `InvBoolToHiddenConverter` | true → Hidden, false → Visible |
| `NullToVisibilityConverter` | null → Collapsed |
| `InvBoolConverter` | Negates a bool, both ways |
| `BoolToChangedPrefixStr` | true → `*` (tab titles of unsaved files) |
| `ColourConverter_black_red`, `BoolToColour_white_red`, `BoolToColour_black_gray`, `BoolToColour_white_gray` | true → first colour, false → second |
| `ViewTemplateDataSelector` | `DataTemplateSelector` that finds a view for a view model |

WPF's own `BooleanToVisibilityConverter` isn't in this list: editors declare it locally under their own key
(`BoolToVisibilityConverter`, `BoolToVis`, ...).

## Brushes (host theme)

Keys follow `<Control>.<State>.<Part>`, for example `Button.Static.Border`, `TreeViewItem.Selected.Background`.
The ones editors use today, which plugins may rely on:

- `App.Border`, `Window.Static.Background`
- `ABrush.Foreground.Deeper`, `ABrush.Foreground.Disabled`, `ABrush.Glyph.Static`
- `Button.Static.Border`, `Button.Static.Foreground`, `Button.Disabled.Foreground`
- `ComboBox.Static.Background`, `ComboBox.Static.Border`
- `TextBox.Static.Background`, `TextBox.Static.Border`
- `GroupBox.Header.Static.Background`
- `ListView.Static.Background`
- `Popup.Static.Background`, `Popup.Static.Foreground`
- `TreeView.Static.Background`
- `TreeViewItem.Selected.Background`, `TreeViewItem.Selected.Border`, `TreeViewItem.Selected.Inactive.Background`,
  `TreeViewItem.Selected.Inactive.Border`
- `ToolBarTrayBackground`, `ToolBarHorizontalBackground`, `ToolBarHorizontalBorder`

The rest of `ControlColours.xaml` and the `ABrush.*` set follow the same scheme and are fine to use, but aren't
pinned by any editor yet.

## Named styles and templates (host theme, `Controls.xaml`)

| Key | Type |
|---|---|
| `CustomWindowStyle` | `Window`: the app's title bar and border. Use it for a plugin's own windows. |
| `HintedTextBox`, `WatermarkTextBox` | `TextBox` with placeholder text |
| `NoBackgroundOnDisabledButton` | `Button` |
| `ExpanderWithBorderBackground` | `Expander` |
| `ComboBoxTemplate` | `ControlTemplate` for `ComboBox` |
| `ExpandCollapseToggleStyle`, `TreeArrow` | Tree expander toggle and its arrow geometry |
| `VerticalSeparator` | `Separator` |
| `ThinGroupBox`, `NoBorderGroupBox`, `SquaredGroupBox`, `DefaultGroupbox` | `GroupBox` variants |

## Other Shared.Ui dictionaries

`OptionalRadioButtonStyle` lives in `Shared.Ui/BaseDialogs/OptionalRadioButtonStyle.xaml`, which the host doesn't
merge. A view that uses it merges that dictionary itself.
