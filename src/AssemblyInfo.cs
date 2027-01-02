using System.Reflection;
using System.Runtime.InteropServices;

// 系统 DLL 只从 System32 加载，不找程序所在的文件夹，以免加载到别人放的同名文件。
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

[assembly: AssemblyTitle("FarSeer 先知 - 魔兽争霸3 单机改键与画面助手")]
[assembly: AssemblyProduct("FarSeer")]
[assembly: AssemblyCopyright("Copyright (c) 2027 FarSeer contributors, MIT License")]
// 三行一起改。最后一行是完整版本号，预发布版带后缀，和 Git 标签一致；规则见 docs/versioning.md。
[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]
[assembly: AssemblyInformationalVersion("4.0.0-rc.1")]
