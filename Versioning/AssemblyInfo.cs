// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Versioning/AssemblyInfo.cs                         NEW FILE
//
//  Gives the DLL a real .NET version instead of 0.0.0.0.
//
//  WHY
//    Every OSWTools.dll build so far has called itself
//      OSWTools, Version=0.0.0.0
//    so error messages, Streamer.bot logs and Windows' file Properties
//    can't tell an old build from a new one. With this file a crash says
//    "Version=1.2.2.0" and you know at a glance which build was loaded.
//
//  ONE SOURCE OF TRUTH
//    The numbers come from OSWVersion.Current, so bumping that one const
//    (as you already do for the product registry) updates everything.
//    This works because joining a const string with a literal is itself
//    a constant, and attributes only accept constants.
//
//  WHAT IT DOESN'T DO
//    OSWTools isn't strong-named (signed), so .NET still ignores the
//    version when it picks which OSWTools.dll to load. This is about
//    SEEING which one loaded, not choosing it. Existing actions keep
//    working; nothing needs recompiling against it.
//
//  NOTE: keep OSWVersion.Current as plain numbers ("1.2.3"). A suffix
//  like "1.2.3-beta" is not a valid AssemblyVersion and the build fails,
//  which at least catches it before release. If you ever want suffixes,
//  leave them on the InformationalVersion line only.
//
//  No .csproj change needed: the project already compiles Versioning\**\*.cs.
// ═══════════════════════════════════════════════════════════════════
using System.Reflection;

[assembly: AssemblyVersion(OSWTools.Versioning.OSWVersion.Current + ".0")]
[assembly: AssemblyFileVersion(OSWTools.Versioning.OSWVersion.Current + ".0")]
[assembly: AssemblyInformationalVersion(OSWTools.Versioning.OSWVersion.Current)]
