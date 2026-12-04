# DocuFlow MSIX package

Build from a Visual Studio developer shell with the C++ tools and Windows SDK installed. Use the reserved app identity and publisher values from Partner Center for a Store build. For a local build, use a separate test identity.

```powershell
./build/Build-Msix.ps1 -IdentityName '<package-name>' -Publisher '<publisher>' `
    -PublisherDisplayName '<display-name>' -Version '0.7.0.0' -Architecture x64
```

Use an ARM64 developer shell and `-Architecture arm64` to produce an ARM64 package. The script also accepts an explicit `-MakeAppxPath` and can build the Explorer DLL with Zig 0.15.2 using `-ZigPath`.

The package contains the app and the Explorer DLL. Windows loads the DLL in a COM surrogate. The DLL checks the per-user menu preference and transfers the entire selection to DocuFlow on invocation.

The script produces an unsigned MSIX. For a local installed test, sign it with a publisher certificate trusted by the test machine, or register the loose payload on a development machine that permits it.

Before distribution, test the installed package on Windows 11. Verify the command for a single file, a folder, and several selected items. Test with DocuFlow running and after exiting it. Turn **Right-click menu** off and on in Settings → Shortcuts, reopening the Explorer menu after each change.
