# PluginInfrastructure — vendored framework

This folder holds the plugin infrastructure from
[NppCSharpPluginPack](https://github.com/molsonkiko/NppCSharpPluginPack) at
commit `6a24316` (Apache 2.0), imported with the maintainer's explicit
decision after reviewing that third-party code runs during the build. See
`../../../NOTICE` for attribution.

## Files brought in

From the template's `NppCSharpPluginPack/PluginInfrastructure/`, everything
except `SettingsBase.cs`:

- `CLikeStringArray.cs`, `Docking_h.cs`, `GatewayDomain.cs`, `MenuCmdID_h.cs`,
  `Msgs_h.cs`, `NotepadPPGateway.cs`, `NppPluginNETBase.cs`,
  `NppPluginNETHelper.cs`, `Preference_h.cs`, `ScintillaGateway.cs`,
  `Scintilla_iface.cs`, `UnmanagedExports.cs`, `Win32.cs`, `resource_h.cs`
- `DllExport/DllExportAttribute.cs`

Nothing else comes with them. No demo forms, utilities, tests, JSON tools,
icons, `.resx`, example dependency, translation or test files, and no release
archives or binaries of any kind. `Preference_h.cs` and `resource_h.cs` stay
even though they sit in the template's `NppDemo.PluginInfrastructure`
namespace, because `NotepadPPGateway.cs` uses that namespace; renaming it
would be churn in vendored code for no benefit.

## Three patches applied on import

Each one gets a comment at the site saying what changed and why.

1. **`NppPluginNETBase.cs`** imports the template's utilities and runs every
   menu name through its `Translator`. Drop the import and use the command
   name as given. Our strings live in `../Spike/Strings.cs`.
2. **`NotepadPPGateway.cs`** imports the same utilities for one call, where it
   asks a static gateway for a file path. Drop the import and call its own
   `GetFilePath`. Keep the `NppDemo.PluginInfrastructure` import; that one is
   real.
3. **`UnmanagedExports.cs`** handles `NPPN_TBMODIFICATION` and
   `NPPN_SHUTDOWN` itself and forwards only everything else. Forward every
   notification to `Main.OnNotification` first, then do the special handling.
   The spike exists to observe startup and shutdown in order, so the two
   notifications the template swallowed are exactly the ones it needs, and
   `NPPN_SHUTDOWN` has to be logged before cleanup runs.

A search of the whole infrastructure folder found no other reference to the
template's utilities: the two imports above, those two call sites, and one
mention in a doc comment in `ScintillaGateway.cs`.

CI on Windows is the first machine that builds this; nothing from the
template was run or built locally to prepare the import.
