//////// Root Folder - Contains shared code used across multiple tools, such as logging, global variable management, and chat message helpers. Each tool (e.g. Bot Eliminator) has its own subfolder with code specific to that tool.
/// OSWTools.csproj
/// <?xml version="1.0" encoding="utf-8"?>
<Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
  <PropertyGroup>
    <Configuration Condition=" '$(Configuration)' == '' ">Debug</Configuration>
    <Platform Condition=" '$(Platform)' == '' ">AnyCPU</Platform>
    <OutputType>Library</OutputType>
    <RootNamespace>OSWTools</RootNamespace>
    <AssemblyName>OSWTools</AssemblyName>
    <TargetFrameworkVersion>v4.8.1</TargetFrameworkVersion>
    <FileAlignment>512</FileAlignment>
    <Deterministic>true</Deterministic>
    <TargetFrameworkProfile />
    <ProjectGuid>{506F3823-40A9-0C9B-C4E7-B9AA4119907D}</ProjectGuid>
  </PropertyGroup>
  <PropertyGroup>
    <LangVersion>7.3</LangVersion>
    <!-- We use no NuGet packages — all references are direct HintPath DLLs.    -->
    <!-- Disabling NuGet resolution prevents Microsoft.NuGet.targets from        -->
    <!-- running the ResolveNuGetPackageAssets target which requires             -->
    <!-- TargetFrameworks (plural) in newer NuGet versions.                      -->
    <ResolveNuGetPackages>false</ResolveNuGetPackages>
    <RestoreProjectStyle>PackagesConfig</RestoreProjectStyle>
  </PropertyGroup>
  <PropertyGroup Condition=" '$(Configuration)|$(Platform)' == 'Debug|AnyCPU' ">
    <DebugSymbols>true</DebugSymbols>
    <DebugType>full</DebugType>
    <Optimize>false</Optimize>
    <OutputPath>bin\Debug\</OutputPath>
    <DefineConstants>DEBUG;TRACE</DefineConstants>
    <ErrorReport>prompt</ErrorReport>
    <WarningLevel>4</WarningLevel>
  </PropertyGroup>
  <PropertyGroup Condition=" '$(Configuration)|$(Platform)' == 'Release|AnyCPU' ">
    <DebugType>pdbonly</DebugType>
    <Optimize>true</Optimize>
    <OutputPath>bin\Release\</OutputPath>
    <DefineConstants>TRACE</DefineConstants>
    <ErrorReport>prompt</ErrorReport>
    <WarningLevel>4</WarningLevel>
  </PropertyGroup>
  <!-- ── Local DLL references ──────────────────────────────────────────────────
       These two Streamer.bot assemblies live in the dlls/ subfolder.
       Copy them from your Streamer.bot installation folder whenever SB updates.
       They are NOT redistributed — .gitignore the dlls/ folder or add a note
       in the README so contributors know where to source them.
  ──────────────────────────────────────────────────────────────────────────── -->
  <ItemGroup>
    <Reference Include="Streamer.bot.Plugin.Interface">
      <SpecificVersion>False</SpecificVersion>
      <HintPath>dlls\Streamer.bot.Plugin.Interface.dll</HintPath>
    </Reference>
    <Reference Include="Streamer.bot.Common">
      <SpecificVersion>False</SpecificVersion>
      <HintPath>dlls\Streamer.bot.Common.dll</HintPath>
    </Reference>
    <Reference Include="Newtonsoft.Json">
      <SpecificVersion>False</SpecificVersion>
      <HintPath>dlls\Newtonsoft.Json.dll</HintPath>
    </Reference>
  </ItemGroup>
  <!-- ── Framework references ──────────────────────────────────────────────────
       Standard .NET 4.8.1 framework assemblies.
       System.Windows.Forms and System.Drawing give us WinForms support
       without needing any NuGet packages.
  ──────────────────────────────────────────────────────────────────────────── -->
  <ItemGroup>
    <Reference Include="System" />
    <Reference Include="System.Core" />
    <Reference Include="System.Net.Http" />
    <Reference Include="System.Data" />
    <Reference Include="System.Xml" />
    <Reference Include="System.Xml.Linq" />
    <Reference Include="Microsoft.CSharp" />
    <Reference Include="System.Windows.Forms" />
    <Reference Include="System.Drawing" />
  </ItemGroup>
  <!-- ── Source files ───────────────────────────────────────────────────────────
       The root OSWLib.cs defines the partial class and constructor.
       Everything else extends it via partial class in subfolders.
  ──────────────────────────────────────────────────────────────────────────── -->
  <ItemGroup>
    <Compile Include="OSWLib.cs" />
    <Compile Include="BotEliminator\**\*.cs" />
    <Compile Include="Theme\**\*.cs" />
    <Compile Include="Core\**\*.cs" />
    <Compile Include="Data\**\*.cs" />
    <Compile Include="Utilities\**\*.cs" />
    <Compile Include="Extensions\**\*.cs" />
    <Compile Include="Versioning\**\*.cs" />
  </ItemGroup>
  <Import Project="$(MSBuildToolsPath)\Microsoft.CSharp.targets" />
</Project>

////OSWLib.cs//
/// using System;
using Streamer.bot.Plugin.Interface;

namespace OSWTools
{
    /// <summary>
    /// OSWLib — the root of all OSW tool functionality.
    ///
    /// This is a partial class. Every file in Core/, Extensions/, and Versioning/
    /// is another piece of this same class, split into files by category.
    /// All of them share the _CPH, _ToolName, and _DebugMode fields below.
    ///
    /// USAGE in any Streamer.bot inline script:
    ///
    ///   using OSWTools;
    ///
    ///   public class CPHInline
    ///   {
    ///       public bool Execute()
    ///       {
    ///           var lib = new OSWLib(CPH, "My Tool Name");
    ///           lib.LogInfo("Tool started.");
    ///           return true;
    ///       }
    ///   }
    ///
    /// IMPORTANT — STA threading:
    ///   OSWLib itself has no thread affinity. If you open a WinForms window,
    ///   wrap it in StaThread.Run() from OSWTools.Utilities as before.
    ///   CPH calls (LogInfo, GetGlobal, etc.) are safe from any thread.
    /// </summary>
    public partial class OSWLib
    {
        // ── Shared fields ─────────────────────────────────────────────────────────
        // Every partial class file in this project can access these directly.

        /// <summary>The live Streamer.bot CPH proxy. Never null after construction.</summary>
        private readonly IInlineInvokeProxy _CPH;

        /// <summary>
        /// The name of the tool using this instance.
        /// Prepended to all log messages: "[My Tool] message here"
        /// </summary>
        private readonly string _ToolName;

        /// <summary>
        /// When true, LogDebug() calls write to the SB log.
        /// Controlled by the global var "osw_DebugMode" (persisted).
        /// </summary>
        private readonly bool _DebugMode;

        // ── Static initialization (once per SB session) ───────────────────────────
        private static bool _staticInitialized = false;
        private static readonly object _initLock = new object();

        // ── Constructors ──────────────────────────────────────────────────────────

        /// <summary>
        /// Primary constructor. Pass CPH and your tool's name.
        /// </summary>
        /// <param name="cph">The CPH object injected by Streamer.bot.</param>
        /// <param name="toolName">
        ///   The display name of the tool creating this instance.
        ///   Used as a prefix in all log output, e.g. "[Achievement System]".
        /// </param>
        public OSWLib(IInlineInvokeProxy cph, string toolName)
        {
            if (cph == null)      throw new ArgumentNullException("cph");
            if (toolName == null) throw new ArgumentNullException("toolName");

            _CPH      = cph;
            _ToolName = toolName;
            _DebugMode = cph.GetGlobalVar<bool>("osw_DebugMode", true);

            InitializeStaticComponents();
        }

        /// <summary>
        /// Convenience constructor when you don't need tool-name logging.
        /// Defaults to "OSWTools" as the tool name.
        /// </summary>
        public OSWLib(IInlineInvokeProxy cph)
            : this(cph, "OSWTools")
        {
        }

        // ── Static initialization ─────────────────────────────────────────────────

        /// <summary>
        /// Runs once per Streamer.bot session regardless of how many tools
        /// construct an OSWLib instance. Thread-safe via double-check locking.
        /// Add any one-time setup here (e.g. ensuring OSWData folder exists).
        /// </summary>
        private void InitializeStaticComponents()
        {
            // Fast path — already done
            if (_staticInitialized) return;

            lock (_initLock)
            {
                // Second check inside the lock in case another thread beat us here
                if (_staticInitialized) return;

                try
                {
                    // Ensure the OSWData root folder exists so tools can write immediately
                    OSWTools.Data.FileManager.EnsureRootFolder();
                    _staticInitialized = true;
                }
                catch (Exception ex)
                {
                    // Silent failure — individual methods handle missing init gracefully.
                    // We still mark as initialized so we don't retry on every construction.
                    _CPH.LogWarn("[OSWTools] Static init failed: " + ex.Message);
                    _staticInitialized = true;
                }
            }
        }
    }
}


//////// BotEliminator Folder - Contains all code related to the Bot Eliminator tool, which allows streamers to maintain exclusion lists of bot accounts for Twitch, YouTube, and Kick. This includes data management, the main manager class, and the settings form.

//// BotEliminatorData.cs//
using System.Collections.Generic;

namespace OSWTools.BotEliminator
{
    public class BotEliminatorData
    {
        public List<string> Twitch { get; set; } = new List<string>();
        public List<string> YouTube { get; set; } = new List<string>();
        public List<string> Kick { get; set; } = new List<string>();
    }
}
////BotEliminatorManager.cs//


using System;
using System.Collections.Generic;
using System.Linq;
using OSWTools.Data;
using OSWTools.Utilities;
using Streamer.bot.Plugin.Interface;

namespace OSWTools.BotEliminator
{
    public class BotEliminatorManager
    {
        private const string ToolName = "BotEliminator";
        private const string FileName = "exclusions";

        private readonly IInlineInvokeProxy _CPH;

        public BotEliminatorManager(IInlineInvokeProxy cph)
        {
            _CPH = cph ?? throw new ArgumentNullException("cph");
        }

        // ── Data access ───────────────────────────────────────────────────────────

        public BotEliminatorData Load()
        {
            MigrateFromGlobalsIfNeeded();
            return OSWData.LoadOrDefault<BotEliminatorData>(ToolName, FileName, new BotEliminatorData());
        }

        public void Save(BotEliminatorData data)
        {
            OSWData.Save<BotEliminatorData>(ToolName, FileName, data);
        }

        // ── Public API ────────────────────────────────────────────────────────────

        public bool IsExcluded(string user)
        {
            if (string.IsNullOrWhiteSpace(user))
                return false;

            string platform = ResolvePlatform();
            if (string.IsNullOrEmpty(platform))
            {
                _CPH.LogWarn("[Bot Eliminator] Could not determine platform — allowing user through.");
                return false;
            }

            string clean = CleanHandle(user);
            var list = GetPlatformList(Load(), platform);
            bool excluded = list.Any(u => string.Equals(u, clean, StringComparison.OrdinalIgnoreCase));

            if (excluded)
                _CPH.LogInfo($"[Bot Eliminator] '{clean}' is excluded on {platform} — halting.");
            else
                _CPH.LogDebug($"[Bot Eliminator] '{clean}' is allowed on {platform} — continuing.");

            return excluded;
        }

        public AddUserResult AddUser(string platformInput, string usernameInput)
        {
            string platform = NormalizePlatform(platformInput);
            if (string.IsNullOrEmpty(platform))
                return new AddUserResult(false, $"Unknown platform '{platformInput}'. Supported: twitch, youtube, kick");

            string target = CleanHandle(usernameInput);
            if (string.IsNullOrEmpty(target))
                return new AddUserResult(false, "Username cannot be empty.");

            var data = Load();
            var list = GetPlatformList(data, platform);

            if (list.Any(u => string.Equals(u, target, StringComparison.OrdinalIgnoreCase)))
                return new AddUserResult(false, $"{target} is already on the {platform} exclusion list.");

            list.Add(target);
            list.Sort(StringComparer.OrdinalIgnoreCase);
            Save(data);

            _CPH.LogInfo($"[Bot Eliminator] Added '{target}' to {platform} exclusion list.");
            return new AddUserResult(true, $"{target} has been added to the {platform} exclusion list.");
        }

        public void ShowSettings()
        {
            DpiHelper.EnsureDpiAware();
            StaThread.Run(() =>
            {
                System.Windows.Forms.Application.EnableVisualStyles();
                System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

                var data = Load();
                using (var form = new BotEliminatorForm(data))
                {
                    form.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
                    if (form.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    {
                        Save(form.Result);
                        _CPH.LogInfo("[Bot Eliminator] Exclusion lists saved.");
                    }
                }
            });
        }

        // ── Platform resolution ───────────────────────────────────────────────────

        public string ResolvePlatform()
        {
            string platform = null;

            if (platform == null && _CPH.TryGetArg("platform", out string platformArg))
                platform = NormalizePlatform(platformArg);

            if (platform == null && _CPH.TryGetArg("eventSource", out string eventSource))
            {
                if (string.Equals(eventSource.Trim(), "command", StringComparison.OrdinalIgnoreCase))
                {
                    if (_CPH.TryGetArg("commandSource", out string commandSource))
                        platform = NormalizePlatform(commandSource);
                }
                else
                {
                    platform = NormalizePlatform(eventSource);
                }
            }

            if (platform == null)
                platform = NormalizePlatform(_CPH.GetSource().ToString());

            return platform;
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private List<string> GetPlatformList(BotEliminatorData data, string platform)
        {
            switch (platform)
            {
                case "Twitch":  return data.Twitch;
                case "YouTube": return data.YouTube;
                case "Kick":    return data.Kick;
                default:        return new List<string>();
            }
        }

        private static string CleanHandle(string u)
        {
            if (string.IsNullOrWhiteSpace(u)) return "";
            return u.Trim().TrimStart('@').ToLowerInvariant();
        }

        private static string NormalizePlatform(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return null;

            switch (source.Trim().ToLowerInvariant())
            {
                case "twitch":
                case "eventsource.twitch":
                    return "Twitch";
                case "youtube":
                case "eventsource.youtube":
                case "eventsource.youtubechat":
                    return "YouTube";
                case "kick":
                case "eventsource.kick":
                    return "Kick";
            }

            string s = source.Trim();
            if (s.Equals("Twitch",  StringComparison.OrdinalIgnoreCase)) return "Twitch";
            if (s.Equals("YouTube", StringComparison.OrdinalIgnoreCase)) return "YouTube";
            if (s.Equals("Kick",    StringComparison.OrdinalIgnoreCase)) return "Kick";

            return null;
        }

        // ── Migration ─────────────────────────────────────────────────────────────

        private void MigrateFromGlobalsIfNeeded()
        {
            if (OSWData.Exists(ToolName, FileName))
                return;

            string t = _CPH.GetGlobalVar<string>("OSUP_Exclude_Twitch",  true) ?? "";
            string y = _CPH.GetGlobalVar<string>("OSUP_Exclude_YouTube", true) ?? "";
            string k = _CPH.GetGlobalVar<string>("OSUP_Exclude_Kick",    true) ?? "";

            if (string.IsNullOrWhiteSpace(t) && string.IsNullOrWhiteSpace(y) && string.IsNullOrWhiteSpace(k))
                return;

            var sep = new[] { "\r\n", "\n", "," };
            var data = new BotEliminatorData
            {
                Twitch  = ParseGlobalList(t, sep),
                YouTube = ParseGlobalList(y, sep),
                Kick    = ParseGlobalList(k, sep)
            };

            OSWData.Save<BotEliminatorData>(ToolName, FileName, data);
            _CPH.LogInfo("[Bot Eliminator] Migrated exclusion lists from globals to OSWData JSON.");
        }

        private static List<string> ParseGlobalList(string raw, string[] separators)
        {
            return raw
                .Split(separators, StringSplitOptions.RemoveEmptyEntries)
                .Select(CleanHandle)
                .Where(u => !string.IsNullOrEmpty(u))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(u => u, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public class AddUserResult
    {
        public bool Success { get; }
        public string Message { get; }

        public AddUserResult(bool success, string message)
        {
            Success = success;
            Message = message;
        }
    }
}

////BotEliminatorForm.cs//

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace OSWTools.BotEliminator
{
    internal class BotEliminatorForm : Form
    {
        private TextBox _txtTwitch;
        private TextBox _txtYouTube;
        private TextBox _txtKick;
        private PictureBox _pic1;
        private PictureBox _pic2;
        private Button _btnSave;
        private Button _btnCancel;

        public BotEliminatorData Result { get; private set; }

        public BotEliminatorForm(BotEliminatorData initial)
        {
            Text = "Bot Exclusion Manager";
            Width = 760;
            Height = 560;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;

            Color gradStart = ColorTranslator.FromHtml("#410000");
            Color gradEnd   = ColorTranslator.FromHtml("#1C1C1C");
            Paint += (s, e) => e.Graphics.FillRectangle(
                new LinearGradientBrush(ClientRectangle, gradStart, gradEnd, 90F),
                ClientRectangle);

            var lblTitle = new Label
            {
                Text      = "Bot Exclusion Manager",
                Font      = new Font(FontFamily.GenericSansSerif, 18, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Size      = new Size(500, 40),
                Location  = new Point((ClientSize.Width - 500) / 2, 10)
            };
            Controls.Add(lblTitle);

            var lblInstr = new Label
            {
                Text      = "Enter one username per line to exclude from achievements:",
                AutoSize  = true,
                BackColor = Color.Transparent,
                Location  = new Point(20, lblTitle.Bottom + 8)
            };
            Controls.Add(lblInstr);

            int colW = (ClientSize.Width - 60) / 3;

            // Twitch column
            var lblTwitch = new Label
            {
 Text = "Twitch Handles:",
                AutoSize = true,
                Font = new Font(FontFamily.GenericSansSerif, 11, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#6441a5"),
                BackColor = Color.Transparent,
                Location = new Point(20, lblInstr.Bottom + 10)
            };
            Controls.Add(lblTwitch);

            _txtTwitch = new TextBox
            {
                Multiline   = true,
                ScrollBars  = ScrollBars.Vertical,
                Size        = new Size(colW, 260),
                Location    = new Point(20, lblTwitch.Bottom + 5),
                Text        = ListToText(initial.Twitch)
            };
            Controls.Add(_txtTwitch);

            // YouTube column
            var lblYouTube = new Label
            {
                Text = "YouTube Handles:",
                AutoSize = true,
                Font = new Font(FontFamily.GenericSansSerif, 11, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#FF0000"),
                BackColor = Color.Transparent,
                Location = new Point(30 + colW, lblInstr.Bottom + 10)
            };
            Controls.Add(lblYouTube);

            _txtYouTube = new TextBox
            {
                Multiline   = true,
                ScrollBars  = ScrollBars.Vertical,
                Size        = new Size(colW, 260),
                Location    = new Point(30 + colW, lblYouTube.Bottom + 5),
                Text        = ListToText(initial.YouTube)
            };
            Controls.Add(_txtYouTube);

            // Kick column
            var lblKick = new Label
            {
                Text = "Kick Handles:",
                AutoSize = true,
                Font = new Font(FontFamily.GenericSansSerif, 12, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#00e701"),
                BackColor = Color.Transparent,
                Location = new Point(40 + (colW * 2), lblInstr.Bottom + 10)
            };
            Controls.Add(lblKick);

            _txtKick = new TextBox
            {
                Multiline   = true,
                ScrollBars  = ScrollBars.Vertical,
                Size        = new Size(colW, 260),
                Location    = new Point(40 + (colW * 2), lblKick.Bottom + 5),
                Text        = ListToText(initial.Kick)
            };
            Controls.Add(_txtKick);

            // Footer links
            int linkY = _txtTwitch.Bottom + 12;
            Controls.Add(MakeLink("More Imports",                          "https://shop.osuphoenix.tv/",                                                                          new Point(20,  linkY)));
            Controls.Add(MakeLink("Contact: OSUPhoenix.Gaming@gmail.com",  "mailto:OSUPhoenix.Gaming@gmail.com",                                                                   new Point(150, linkY)));
            Controls.Add(MakeLink("Join Discord",                          "https://discord.gg/TGPwXM7Kfv",                                                                        new Point(20,  linkY + 25)));
            Controls.Add(MakeLink("Docs & Instructions",                   "https://osuphoenix.notion.site/OSUPhoenix-s-Bot-Eliminator-202e67e6e2b2800cb326f492480e5064?pvs=4",   new Point(150, linkY + 25)));

            _pic1 = new PictureBox
            {
                ImageLocation = "https://avatars.githubusercontent.com/u/89166980?s=200&v=4",
                Location      = new Point(ClientSize.Width - 170, linkY - 5),
                Size          = new Size(75, 75),
                SizeMode      = PictureBoxSizeMode.StretchImage,
                BackColor     = Color.Transparent
            };
            Controls.Add(_pic1);

            _pic2 = new PictureBox
            {
                                ImageLocation = "https://i0.wp.com/osuphoenix.tv/wp-content/uploads/2025/11/StreamWorks-500-px.webp?resize=150%2C150&ssl=1",
                Location      = new Point(ClientSize.Width - 90, linkY - 5),
                Size          = new Size(75, 75),
                SizeMode      = PictureBoxSizeMode.StretchImage,
                BackColor     = Color.Transparent
            };
            Controls.Add(_pic2);

            // Save / Cancel
            _btnSave = new Button
            {
                Text         = "Save",
                Width        = 95,
                Location     = new Point((ClientSize.Width / 2) - 110, ClientSize.Height - 65),
                DialogResult = DialogResult.OK
            };
            _btnCancel = new Button
            {
                Text         = "Cancel",
                Width        = 95,
                Location     = new Point((ClientSize.Width / 2) + 15, ClientSize.Height - 65),
                DialogResult = DialogResult.Cancel
            };
            Controls.Add(_btnSave);
            Controls.Add(_btnCancel);
            CancelButton = _btnCancel;

            KeyEventHandler allowNewline = (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                    e.SuppressKeyPress = false;
            };
            _txtTwitch.KeyDown  += allowNewline;
            _txtYouTube.KeyDown += allowNewline;
            _txtKick.KeyDown    += allowNewline;

            _btnSave.Click += (s, e) =>
            {
                Result = new BotEliminatorData
                {
                    Twitch  = TextToList(_txtTwitch.Text),
                    YouTube = TextToList(_txtYouTube.Text),
                    Kick    = TextToList(_txtKick.Text)
                };
                Close();
            };
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        private static string ListToText(List<string> list)
        {
            return list == null ? "" : string.Join("\r\n", list);
        }

        private static List<string> TextToList(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new List<string>();

            return text
                .Replace("\r\n", "\n")
                .Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().TrimStart('@').ToLowerInvariant())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static LinkLabel MakeLink(string text, string url, Point location)
        {
            var l = new LinkLabel
            {
                Text      = text,
                AutoSize  = true,
                BackColor = Color.Transparent,
                Location  = location
            };
            l.LinkClicked += (s, e) => System.Diagnostics.Process.Start(url);
            return l;
        }
    }
}

//////// Core Folder - Contains shared utilities and data management code used across multiple tools, such as OSWData for JSON file handling and DpiHelper for ensuring DPI awareness in forms.
/// Actions.cs//

using System;

namespace OSWTools
{
    /// <summary>
    /// Streamer.bot action execution helpers.
    ///
    /// NOTE: GetEventType() and GetSource() are intentionally NOT wrapped here.
    /// The EventType and EventSource enums live inside Streamer.bot's own
    /// assemblies and their exact namespaces vary between SB versions.
    /// Call CPH.GetEventType() and CPH.GetSource() directly in your scripts.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///   bool ok = lib.RunAction("Next Clip");
    ///   lib.RunActionRequired("Next Clip");
    ///   lib.Wait(2000);
    /// </summary>
    public partial class OSWLib
    {
        /// <summary>
        /// Runs a Streamer.bot action by name.
        /// Returns true if found and queued. Logs a warning if not found.
        /// </summary>
        public bool RunAction(string actionName, bool runImmediately = true)
        {
            if (string.IsNullOrWhiteSpace(actionName)) return false;
            try
            {
                bool result = _CPH.RunAction(actionName, runImmediately);
                if (!result)
                    LogWarn("RunAction: action not found — '" + actionName + "'");
                return result;
            }
            catch (Exception ex)
            {
                LogError("RunAction threw for '" + actionName + "': " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Runs a required action — logs an error (not just a warning) if not found.
        /// Use for actions that are critical to your tool's operation.
        /// </summary>
        public bool RunActionRequired(string actionName, bool runImmediately = true)
        {
            bool result = RunAction(actionName, runImmediately);
            if (!result)
                LogError("Required action '" + actionName + "' was not found. " +
                         "Create an action with this exact name in Streamer.bot.");
            return result;
        }

        /// <summary>
        /// Pauses execution for the given number of milliseconds.
        /// Uses Streamer.bot's own Wait() so it respects SB's threading model.
        /// </summary>
        public void Wait(int milliseconds)
        {
            if (milliseconds <= 0) return;
            _CPH.Wait(milliseconds);
        }

        /// <summary>
        /// Runs a Streamer.bot action by its internal GUID.
        /// Useful when action names might change but the GUID stays stable.
        /// </summary>
        public bool RunActionById(string actionId, bool runImmediately = true)
        {
            if (string.IsNullOrWhiteSpace(actionId)) return false;
            try { return _CPH.RunActionById(actionId, runImmediately); }
            catch (Exception ex)
            {
                LogError("RunActionById threw for '" + actionId + "': " + ex.Message);
                return false;
            }
        }
    }
}

////Chat.cs//

namespace OSWTools
{
    /// <summary>
    /// Chat message helpers.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   // Send to a specific platform
    ///   lib.SendTwitchMessage("Hello Twitch!");
    ///   lib.SendYouTubeMessage("Hello YouTube!");
    ///   lib.SendKickMessage("Hello Kick!");
    ///
    ///   // Send as bot account (if configured in SB)
    ///   lib.SendTwitchMessage("Hello!", asBot: true);
    ///
    ///   // Send to ALL platforms at once
    ///   lib.BroadcastMessage("Hello everywhere!");
    ///
    ///   // Send to a platform by name string
    ///   lib.SendMessageToPlatform("youtube", "Hello!");
    ///
    ///   // Apply token substitution before sending (sends to Twitch)
    ///   lib.SendTemplate("Now showing clips from {user}!", "userName", "OSUPhoenix");
    /// </summary>
    public partial class OSWLib
    {
        // ── Platform-specific senders ─────────────────────────────────────────
        //
        // Each method matches the full CPH signature for its platform:
        //   Twitch:  CPH.SendMessage(message, useBot, fallback)
        //   YouTube: CPH.SendYouTubeMessage(message, useBot, fallback, broadcastId)
        //   Kick:    CPH.SendKickMessage(message, useBot, fallback)
        //
        // The asBot parameter controls useBot. When asBot is true, fallback
        // defaults to true as well (meaning: try bot first, fall back to
        // broadcaster if bot isn't connected). Pass fallback: false if you
        // want bot-only with no fallback.

        /// <summary>
        /// Sends a chat message to Twitch.
        ///
        /// Wraps CPH.SendMessage(message, useBot, fallback).
        /// </summary>
        /// <param name="message">The message text to send.</param>
        /// <param name="asBot">
        ///   true  → send using the Twitch Bot account.
        ///   false → send using the Twitch Broadcaster account (default).
        /// </param>
        /// <param name="fallback">
        ///   true  → if asBot is true and bot is offline, fall back to broadcaster (default).
        ///   false → if asBot is true and bot is offline, do nothing.
        /// </param>
        public void SendTwitchMessage(string message, bool asBot = false, bool fallback = true)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            try
            {
                _CPH.SendMessage(message, asBot, fallback);
            }
            catch
            {
                LogError("SendTwitchMessage failed: " + message);
            }
        }

        /// <summary>
        /// Sends a message to YouTube chat.
        ///
        /// Wraps CPH.SendYouTubeMessage(message, useBot, fallback, broadcastId).
        /// </summary>
        /// <param name="message">The message text to send.</param>
        /// <param name="asBot">
        ///   true  → send using the YouTube Bot account.
        ///   false → send using the YouTube Broadcaster account (default).
        /// </param>
        /// <param name="fallback">
        ///   true  → if asBot is true and bot is offline, fall back to broadcaster (default).
        ///   false → if asBot is true and bot is offline, do nothing.
        /// </param>
        /// <param name="broadcastId">
        ///   Optional YouTube broadcast ID. Pass null to use the default/active broadcast.
        ///   Only needed for multi-broadcast setups.
        /// </param>
        public void SendYouTubeMessage(string message, bool asBot = false, bool fallback = true, string broadcastId = null)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            try
            {
                _CPH.SendYouTubeMessage(message, asBot, fallback, broadcastId);
            }
            catch
            {
                LogError("SendYouTubeMessage failed: " + message);
            }
        }

        /// <summary>
        /// Sends a message to Kick chat.
        ///
        /// Wraps CPH.SendKickMessage(message, useBot, fallback).
        /// </summary>
        /// <param name="message">The message text to send.</param>
        /// <param name="asBot">
        ///   true  → send using the Kick Bot account.
        ///   false → send using the Kick Broadcaster account (default).
        /// </param>
        /// <param name="fallback">
        ///   true  → if asBot is true and bot is offline, fall back to broadcaster (default).
        ///   false → if asBot is true and bot is offline, do nothing.
        /// </param>
        public void SendKickMessage(string message, bool asBot = false, bool fallback = true)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            try
            {
                _CPH.SendKickMessage(message, asBot, fallback);
            }
            catch
            {
                LogError("SendKickMessage failed: " + message);
            }
        }

        // ── Multi-platform senders ────────────────────────────────────────────

        /// <summary>
        /// Sends the same message to all three platforms (Twitch, YouTube, Kick).
        /// Use for announcements that should reach every chat simultaneously.
        ///
        /// Each platform is called by its explicit method — one send per
        /// platform, no duplicates.
        /// </summary>
        public void BroadcastMessage(string message, bool asBot = false)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            SendTwitchMessage(message, asBot);
            SendYouTubeMessage(message);
            SendKickMessage(message);
        }

        /// <summary>
        /// Sends a message to the specified platform only.
        /// platform: "twitch" | "youtube" | "kick"
        /// Falls back to Twitch for unknown platforms.
        /// </summary>
        public void SendMessageToPlatform(string platform, string message, bool asBot = false)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            switch ((platform ?? string.Empty).ToLowerInvariant())
            {
                case "youtube": SendYouTubeMessage(message, asBot); break;
                case "kick":    SendKickMessage(message, asBot);    break;
                default:        SendTwitchMessage(message, asBot);  break;
            }
        }

        // ── Backward-compatible sender ────────────────────────────────────────

        /// <summary>
        /// Sends a chat message to Twitch.
        ///
        /// NOTE: This method exists for backward compatibility with existing
        /// tool scripts. For new code, prefer SendTwitchMessage() which makes
        /// the target platform explicit.
        ///
        /// CPH.SendMessage() is Twitch-specific per the Streamer.bot docs.
        /// </summary>
        public void SendMessage(string message, bool asBot = false)
        {
            SendTwitchMessage(message, asBot);
        }

        // ── Reply ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Sends a reply message on Twitch chat.
        ///
        /// NOTE: This currently calls SendTwitchMessage which does a regular
        /// send. For threaded replies, use CPH.TwitchReplyToMessage() directly
        /// with the message ID from args.
        /// </summary>
        public void SendReply(string message, bool asBot = false)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            SendTwitchMessage(message, asBot);
        }

        // ── Template ──────────────────────────────────────────────────────────

        /// <summary>
        /// Sends a message built from a template string by replacing
        /// {token} placeholders with provided values. Sends to Twitch.
        ///
        /// Tokens and values are paired in order:
        ///   lib.SendTemplate("Hi {user}, you have {points} points!",
        ///       "user",   "OSUPhoenix",
        ///       "points", "500");
        /// </summary>
        public void SendTemplate(string template, params string[] tokenValuePairs)
        {
            if (string.IsNullOrWhiteSpace(template)) return;

            string message = ApplyTemplate(template, tokenValuePairs);
            SendTwitchMessage(message);
        }

        // ── Internal ──────────────────────────────────────────────────────────

        /// <summary>
        /// Replaces {token} placeholders in a template string.
        /// tokenValuePairs must have an even number of elements: token, value, token, value...
        /// </summary>
        internal string ApplyTemplate(string template, params string[] tokenValuePairs)
        {
            if (string.IsNullOrWhiteSpace(template))       return template;
            if (tokenValuePairs == null)                    return template;
            if (tokenValuePairs.Length % 2 != 0)
            {
                LogWarn("ApplyTemplate: odd number of token/value pairs — last token ignored.");
            }

            string result = template;
            for (int i = 0; i + 1 < tokenValuePairs.Length; i += 2)
            {
                string token = tokenValuePairs[i]     ?? "";
                string value = tokenValuePairs[i + 1] ?? "";
                result = result.Replace("{" + token + "}", value);
            }
            return result;
        }
    }
}


/////Globals.cs//

namespace OSWTools
{
    /// <summary>
    /// Typed, safe wrappers for Streamer.bot global variables.
    ///
    /// WHY THIS EXISTS:
    /// Every script previously had its own version of:
    ///   CPH.GetGlobalVar&lt;T&gt;(key, true) ?? fallback
    /// with inconsistent naming (SafeGetBool, GetGlobalInt, etc.).
    /// These methods standardize that pattern across all OSW tools.
    ///
    /// PERSISTED vs SESSION:
    ///   persisted = true  → survives Streamer.bot restart (saved to disk by SB)
    ///   persisted = false → lives only for the current SB session (in-memory)
    ///   Most settings should be persisted. Runtime state (e.g. "is rotation active")
    ///   should be session-only.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   // Get with fallback — never throws, never returns null for value types
    ///   int    delay   = lib.GetGlobal("ClipPlayer_DelaySeconds", 5);
    ///   bool   active  = lib.GetGlobal("ClipPlayer_Active",       false);
    ///   string source  = lib.GetGlobal("ClipPlayer_SourceName",   "");
    ///
    ///   // Set — persisted by default
    ///   lib.SetGlobal("ClipPlayer_DelaySeconds", 10);
    ///   lib.SetGlobal("ClipPlayer_Active", true, persisted: false); // session only
    /// </summary>
    public partial class OSWLib
    {
        // ── Get ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Gets a persisted global variable, returning <paramref name="fallback"/>
        /// if the key doesn't exist or the value is null.
        /// </summary>
        public T GetGlobal<T>(string key, T fallback = default(T))
        {
            try
            {
                T value = _CPH.GetGlobalVar<T>(key, true);
                if (value == null) return fallback;
                return value;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Gets a session-only (non-persisted) global variable.
        /// Use for runtime state that should reset when SB restarts.
        /// </summary>
        public T GetGlobalSession<T>(string key, T fallback = default(T))
        {
            try
            {
                T value = _CPH.GetGlobalVar<T>(key, false);
                if (value == null) return fallback;
                return value;
            }
            catch
            {
                return fallback;
            }
        }

        // ── Set ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Sets a global variable. Persisted by default (survives SB restart).
        /// Pass persisted: false for session-only runtime state.
        /// </summary>
        public void SetGlobal<T>(string key, T value, bool persisted = true)
        {
            try
            {
                _CPH.SetGlobalVar(key, value, persisted);
            }
            catch
            {
                LogError("SetGlobal failed for key: " + key);
            }
        }

        // ── Unset ─────────────────────────────────────────────────────────────────

        /// <summary>Removes a persisted global variable.</summary>
        public void UnsetGlobal(string key)
        {
            try { _CPH.UnsetGlobalVar(key, true); }
            catch { /* best effort */ }
        }

        /// <summary>Removes a session-only global variable.</summary>
        public void UnsetGlobalSession(string key)
        {
            try { _CPH.UnsetGlobalVar(key, false); }
            catch { /* best effort */ }
        }
    }
}

////Logging.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Logging helpers — all messages are prefixed with the tool name
    /// so the Streamer.bot log is readable when multiple tools are active.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "Achievement System");
    ///   lib.LogInfo("Starting up");        // → [Achievement System] Starting up
    ///   lib.LogWarn("Missing setting");    // → [Achievement System] Missing setting
    ///   lib.LogError("Save failed");       // → [Achievement System] Save failed
    ///   lib.LogDebug("Raw value: 42");     // → only appears when osw_DebugMode = true
    /// </summary>
    public partial class OSWLib
    {
        /// <summary>Writes an informational message to the Streamer.bot log.</summary>
        public void LogInfo(string message)
        {
            _CPH.LogInfo(Prefix(message));
        }

        /// <summary>Writes a warning message to the Streamer.bot log.</summary>
        public void LogWarn(string message)
        {
            _CPH.LogWarn(Prefix(message));
        }

        /// <summary>Writes an error message to the Streamer.bot log.</summary>
        public void LogError(string message)
        {
            _CPH.LogError(Prefix(message));
        }

        /// <summary>
        /// Writes a debug message — only appears when the global var
        /// "osw_DebugMode" is true. Use for verbose diagnostic output
        /// that would be noise during normal operation.
        /// </summary>
        public void LogDebug(string message)
        {
            if (_DebugMode)
                _CPH.LogInfo(Prefix("[DEBUG] " + message));
        }

        // ── Internal ──────────────────────────────────────────────────────────────

        /// <summary>Wraps a message with the tool name prefix.</summary>
        private string Prefix(string message)
        {
            return "[" + _ToolName + "] " + message;
        }
    }
}

////Notifications.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Notification helpers for surfacing messages outside of the SB log.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///   lib.ShowToast("Achievement System", "Config updated successfully.");
    /// </summary>
    public partial class OSWLib
    {
        /// <summary>
        /// Shows a Windows toast notification in the Streamer.bot notification area.
        /// Safe to call — falls back to a log warning if the toast API fails.
        /// </summary>
        public void ShowToast(string title, string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            try
            {
                _CPH.ShowToastNotification(title ?? _ToolName, message);
            }
            catch
            {
                // Toast unavailable (e.g. running headless) — fall back to log
                LogWarn("Toast: " + message);
            }
        }

        /// <summary>
        /// Shows a toast notification using the tool name as the title.
        /// </summary>
        public void ShowToast(string message)
        {
            ShowToast(_ToolName, message);
        }
    }
}

////UserVars.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Platform-aware user variable helpers.
    ///
    /// WHY THIS EXISTS:
    /// Streamer.bot stores user variables per-platform. Every script that
    /// touched user vars had its own if/else chain:
    ///   if (platform == "twitch") CPH.GetTwitchUserVar(...)
    ///   else if (platform == "youtube") CPH.GetYouTubeUserVar(...)
    ///   else ...
    ///
    /// These methods centralise that routing so you never write it again.
    /// Platform strings are always lowercase: "twitch", "youtube", "kick".
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "Viewer Last Seen");
    ///
    ///   // Get a user variable (persisted)
    ///   string lastSeen = lib.GetUserVar&lt;string&gt;(platform, userName, "lastSeenDate", "");
    ///
    ///   // Set a user variable (persisted)
    ///   lib.SetUserVar(platform, userName, "lastSeenDate", DateTime.UtcNow.ToString("o"));
    ///
    ///   // Unset a user variable
    ///   lib.UnsetUserVar(platform, userName, "lastSeenDate");
    /// </summary>
    public partial class OSWLib
    {
        // ── Get ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Gets a user variable for the given platform and username.
        /// Returns <paramref name="fallback"/> if not found or on error.
        /// Persisted by default.
        /// </summary>
        public T GetUserVar<T>(string platform, string userName, string key, T fallback = default(T))
        {
            try
            {
                T value;
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        value = _CPH.GetYouTubeUserVar<T>(userName, key, true);
                        break;
                    case "kick":
                        value = _CPH.GetKickUserVar<T>(userName, key, true);
                        break;
                    default: // twitch
                        value = _CPH.GetTwitchUserVar<T>(userName, key, true);
                        break;
                }
                if (value == null) return fallback;
                return value;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Gets a user variable by user ID rather than username.
        /// Useful when you have an ID but not the current display name.
        /// </summary>
        public T GetUserVarById<T>(string platform, string userId, string key, T fallback = default(T))
        {
            try
            {
                T value;
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        value = _CPH.GetYouTubeUserVarById<T>(userId, key, true);
                        break;
                    case "kick":
                        value = _CPH.GetKickUserVarById<T>(userId, key, true);
                        break;
                    default: // twitch
                        value = _CPH.GetTwitchUserVarById<T>(userId, key, true);
                        break;
                }
                if (value == null) return fallback;
                return value;
            }
            catch
            {
                return fallback;
            }
        }

        // ── Set ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Sets a user variable for the given platform and username.
        /// Persisted by default.
        /// </summary>
        public void SetUserVar<T>(string platform, string userName, string key, T value, bool persisted = true)
        {
            try
            {
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        _CPH.SetYouTubeUserVar(userName, key, value, persisted);
                        break;
                    case "kick":
                        _CPH.SetKickUserVar(userName, key, value, persisted);
                        break;
                    default: // twitch
                        _CPH.SetTwitchUserVar(userName, key, value, persisted);
                        break;
                }
            }
            catch
            {
                LogError("SetUserVar failed — platform: " + platform + " user: " + userName + " key: " + key);
            }
        }

        /// <summary>
        /// Sets a user variable by user ID rather than username.
        /// Useful when you have the ID (e.g. from Twitch API) but not the current display name.
        /// </summary>
        public void SetUserVarById<T>(string platform, string userId, string key, T value, bool persisted = true)
        {
            try
            {
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        _CPH.SetYouTubeUserVarById(userId, key, value, persisted);
                        break;
                    case "kick":
                        _CPH.SetKickUserVarById(userId, key, value, persisted);
                        break;
                    default:
                        _CPH.SetTwitchUserVarById(userId, key, value, persisted);
                        break;
                }
            }
            catch
            {
                LogError("SetUserVarById failed — platform: " + platform + " id: " + userId + " key: " + key);
            }
        }

        // ── Bulk (GetUsersVar) ────────────────────────────────────────────────────

        /// <summary>
        /// Returns all users who have a value stored for the given variable key on
        /// the specified platform. Returns an empty list on error.
        ///
        /// The returned list contains UserVariableValue&lt;T&gt; objects with:
        ///   .UserId, .Username, .Value
        ///
        /// USAGE:
        ///   var allProgress = lib.GetUsersVar&lt;string&gt;("twitch", "OSUP_SAS_Progress");
        ///   foreach (var entry in allProgress)
        ///       CPH.LogInfo(entry.UserName + " → " + entry.Value);
        /// </summary>
        public System.Collections.Generic.List<Streamer.bot.Plugin.Interface.Model.UserVariableValue<T>>
            GetUsersVar<T>(string platform, string key, bool persisted = true)
        {
            try
            {
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        return _CPH.GetYouTubeUsersVar<T>(key, persisted)
                            ?? new System.Collections.Generic.List<Streamer.bot.Plugin.Interface.Model.UserVariableValue<T>>();
                    case "kick":
                        return _CPH.GetKickUsersVar<T>(key, persisted)
                            ?? new System.Collections.Generic.List<Streamer.bot.Plugin.Interface.Model.UserVariableValue<T>>();
                    default:
                        return _CPH.GetTwitchUsersVar<T>(key, persisted)
                            ?? new System.Collections.Generic.List<Streamer.bot.Plugin.Interface.Model.UserVariableValue<T>>();
                }
            }
            catch
            {
                return new System.Collections.Generic.List<Streamer.bot.Plugin.Interface.Model.UserVariableValue<T>>();
            }
        }

        // ── Platform resolution ───────────────────────────────────────────────────

        /// <summary>
        /// Identifies which platform a user belongs to by checking whether they
        /// have a stored value for a given variable key across all three platforms.
        ///
        /// This is the pattern used throughout SAS when a donation or merch event
        /// provides a username but not a platform — we check all three and return
        /// the first hit.
        ///
        /// Returns "Twitch", "YouTube", "Kick", or empty string if not found on any.
        ///
        /// USAGE:
        ///   string platform = lib.ResolveUserPlatform("OSUPhoenix", "OSUP_SAS_Progress");
        ///   if (string.IsNullOrEmpty(platform))
        ///       // user not known on any platform
        /// </summary>
        public string ResolveUserPlatform(string userName, string varKey, bool persisted = true)
        {
            if (string.IsNullOrWhiteSpace(userName)) return string.Empty;
            try
            {
                if (_CPH.GetTwitchUserVar<string>(userName, varKey, persisted) != null)
                    return "Twitch";
            }
            catch { }
            try
            {
                if (_CPH.GetYouTubeUserVar<string>(userName, varKey, persisted) != null)
                    return "YouTube";
            }
            catch { }
            try
            {
                if (_CPH.GetKickUserVar<string>(userName, varKey, persisted) != null)
                    return "Kick";
            }
            catch { }
            return string.Empty;
        }

        // ── Unset ─────────────────────────────────────────────────────────────────
        /// <summary>Removes a user variable for the given platform and username.</summary>
        public void UnsetUserVar(string platform, string userName, string key, bool persisted = true)
        {
            try
            {
                switch (NormalisePlatform(platform))
                {
                    case "youtube":
                        _CPH.UnsetYouTubeUserVar(userName, key, persisted);
                        break;
                    case "kick":
                        _CPH.UnsetKickUserVar(userName, key, persisted);
                        break;
                    default:
                        _CPH.UnsetTwitchUserVar(userName, key, persisted);
                        break;
                }
            }
            catch { /* best effort */ }
        }

        // ── Internal ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Normalises a platform string to lowercase.
        /// Accepts "Twitch", "TWITCH", "twitch" — all become "twitch".
        /// Unknown values fall through to "twitch" as the default.
        /// </summary>
        private string NormalisePlatform(string platform)
        {
            if (string.IsNullOrWhiteSpace(platform)) return "twitch";
            return platform.ToLowerInvariant();
        }
    }
}

//////// Data Folder
/// DataMigration.cs//
/// using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace OSWTools.Data
{
    /// <summary>The result of running a single migration step.</summary>
    public class MigrationResult
    {
        public bool     Succeeded   { get; set; }
        public string   ToolName    { get; set; }
        public string   Description { get; set; }
        public string   Message     { get; set; }
        public DateTime RanAt       { get; set; }
    }

    /// <summary>
    /// Base class for a one-time data migration step.
    /// Subclass this to migrate data from globals to files, or to upgrade a schema.
    ///
    /// Example:
    ///   public class MigrateGlobalsToFiles : MigrationStep
    ///   {
    ///       public override string ToolName      { get { return "Achievements"; } }
    ///       public override string Description   { get { return "Move data from global vars to JSON files"; } }
    ///       public override string TargetVersion { get { return "1.0.0"; } }
    ///
    ///       public override bool Migrate()
    ///       {
    ///           // read old data, write via OSWData.Save(...)
    ///           return true; // true = success, step won't run again
    ///       }
    ///   }
    /// </summary>
    public abstract class MigrationStep
    {
        /// <summary>The tool this migration belongs to. Must match the toolName used in OSWData calls.</summary>
        public abstract string ToolName { get; }

        /// <summary>Human-readable description shown in migration logs.</summary>
        public abstract string Description { get; }

        /// <summary>
        /// Version tag for this step. Used to track whether it has already run.
        /// Use a unique string per step — e.g. "1.0.0", "2.0.0-schema", etc.
        /// </summary>
        public abstract string TargetVersion { get; }

        /// <summary>Performs the migration. Return true on success, false on failure.</summary>
        public abstract bool Migrate();
    }

    /// <summary>
    /// Runs one-time data migration steps for OSW tools.
    ///
    /// Each registered step runs exactly once — completion is tracked in a
    /// _meta.json file per tool. Re-running is safe: already-completed steps
    /// are skipped automatically.
    ///
    /// Usage (call once at tool startup):
    ///   DataMigration.RegisterStep(new MigrateGlobalsToFiles());
    ///   var results = DataMigration.RunPendingMigrations("Achievements");
    ///   foreach (var r in results)
    ///       if (!r.Succeeded) LogError(r.Message);
    /// </summary>
    public static class DataMigration
    {
        private static readonly Dictionary<string, List<MigrationStep>> _steps
            = new Dictionary<string, List<MigrationStep>>(StringComparer.OrdinalIgnoreCase);

        private const string MetaFileName = "_meta";

        // ── Registration ──────────────────────────────────────────────────────────

        /// <summary>Registers a migration step. Steps run in registration order.</summary>
        public static void RegisterStep(MigrationStep step)
        {
            if (!_steps.ContainsKey(step.ToolName))
                _steps[step.ToolName] = new List<MigrationStep>();

            _steps[step.ToolName].Add(step);
        }

        // ── Run ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Runs all pending migration steps for a tool.
        /// A step is pending if it has not been recorded as completed in _meta.json.
        /// Returns results for every step that was attempted.
        /// </summary>
        public static List<MigrationResult> RunPendingMigrations(string toolName)
        {
            List<MigrationResult> results = new List<MigrationResult>();

            List<MigrationStep> steps;
            if (!_steps.TryGetValue(toolName, out steps) || steps.Count == 0)
                return results;

            ToolMeta meta = LoadMeta(toolName);

            foreach (MigrationStep step in steps)
            {
                if (meta.CompletedSteps.Contains(step.TargetVersion))
                    continue; // already ran

                bool success = false;
                string message;

                try
                {
                    success = step.Migrate();
                    message = success
                        ? "Migration '" + step.Description + "' completed successfully."
                        : "Migration '" + step.Description + "' returned false (check your Migrate() logic).";
                }
                catch (Exception ex)
                {
                    message = "Migration '" + step.Description + "' threw an exception: " + ex.Message;
                }

                results.Add(new MigrationResult
                {
                    Succeeded   = success,
                    ToolName    = toolName,
                    Description = step.Description,
                    Message     = message,
                    RanAt       = DateTime.Now
                });

                if (success)
                {
                    meta.CompletedSteps.Add(step.TargetVersion);
                    SaveMeta(toolName, meta);
                }
            }

            return results;
        }

        // ── Helpers for Writing Migration Steps ───────────────────────────────────

        /// <summary>
        /// Reads raw text from a file path.
        /// Returns null if the file does not exist.
        /// </summary>
        public static string ReadRawFile(string filePath)
        {
            return File.Exists(filePath) ? File.ReadAllText(filePath) : null;
        }

        /// <summary>
        /// Deserializes JSON from a file path into the given type.
        /// Returns the type's default value if the file doesn't exist or can't be parsed.
        /// </summary>
        public static T ReadOldJson<T>(string filePath)
        {
            if (!File.Exists(filePath)) return default(T);
            try
            {
                return JsonConvert.DeserializeObject<T>(File.ReadAllText(filePath));
            }
            catch (Exception)
            {
                return default(T);
            }
        }

        // ── Meta (internal) ───────────────────────────────────────────────────────

        private class ToolMeta
        {
            public HashSet<string> CompletedSteps { get; set; }

            public ToolMeta()
            {
                CompletedSteps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private static ToolMeta LoadMeta(string toolName)
        {
            return OSWData.LoadOrDefault(toolName, MetaFileName, new ToolMeta());
        }

        private static void SaveMeta(string toolName, ToolMeta meta)
        {
            OSWData.Save(toolName, MetaFileName, meta);
        }
    }
}

////FileManager.cs//
/// using System;
using System.Collections.Generic;
using System.IO;

namespace OSWTools.Data
{
    /// <summary>
    /// Internal helper that constructs all file paths used by OSWData and SafeWriter.
    /// All OSW data lives under: {Streamer.bot folder}/OSWData/{ToolName}/{fileName}.json
    ///
    /// This class is internal — your scripts use OSWData, not FileManager directly.
    /// </summary>
    internal static class FileManager
    {
        // ── Root ──────────────────────────────────────────────────────────────────

        // AppDomain.CurrentDomain.BaseDirectory points to wherever Streamer.bot.exe
        // lives, making OSWData a sibling folder to the executable.
        private static string DataRoot
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "OSWData"); }
        }

        // ── Path builders ─────────────────────────────────────────────────────────

        /// <summary>Returns the folder for a specific tool. e.g. .../OSWData/SAS/</summary>
        public static string GetToolFolder(string toolName)
        {
            return Path.Combine(DataRoot, Sanitize(toolName));
        }

        /// <summary>
        /// Returns the full path for a data file.
        /// Appends .json automatically if no extension is present.
        /// </summary>
        public static string GetFilePath(string toolName, string fileName)
        {
            string name = Path.HasExtension(fileName) ? fileName : fileName + ".json";
            return Path.Combine(GetToolFolder(toolName), Sanitize(name));
        }

        /// <summary>Returns the .tmp write path for a given file path.</summary>
        public static string GetTempPath(string filePath)   { return filePath + ".tmp"; }

        /// <summary>Returns the .bak backup path for a given file path.</summary>
        public static string GetBackupPath(string filePath) { return filePath + ".bak"; }

        // ── Folder management ─────────────────────────────────────────────────────

        /// <summary>
        /// Creates the OSWData root folder if it doesn't exist.
        /// Called once during OSWLib static initialization.
        /// </summary>
        public static void EnsureRootFolder()
        {
            Directory.CreateDirectory(DataRoot);
        }

        /// <summary>Creates a tool's data folder if it doesn't already exist.</summary>
        public static void EnsureToolFolder(string toolName)
        {
            Directory.CreateDirectory(GetToolFolder(toolName));
        }

        /// <summary>Returns true if the tool's data folder exists.</summary>
        public static bool ToolFolderExists(string toolName)
        {
            return Directory.Exists(GetToolFolder(toolName));
        }

        /// <summary>Returns all .json files in a tool's data folder.</summary>
        public static IEnumerable<string> GetAllFiles(string toolName)
        {
            string folder = GetToolFolder(toolName);
            if (!Directory.Exists(folder)) return new string[0];
            return Directory.GetFiles(folder, "*.json");
        }

        // ── Internal ──────────────────────────────────────────────────────────────

        private static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c.ToString(), "_");
            return name;
        }
    }
}

////OSWData.cs//
/// using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace OSWTools.Data
{
    /// <summary>
    /// OSWData is the main public API for all data storage in OSW tools.
    /// FileManager and SafeWriter are internal implementation details.
    ///
    /// All data is stored as JSON files under:
    ///   {Streamer.bot folder}/OSWData/{toolName}/{fileName}.json
    ///
    /// Quick reference:
    ///   Save   -> OSWData.Save("Achievements", "progress", myObject);
    ///   Load   -> var obj = OSWData.Load("Achievements", "progress", new MyType());
    ///   Exists -> OSWData.Exists("Achievements", "progress")
    ///   Delete -> OSWData.Delete("Achievements", "progress")
    /// </summary>
    public static class OSWData
    {
        private static readonly JsonSerializerSettings _settings = new JsonSerializerSettings
        {
            Formatting           = Formatting.Indented,
            NullValueHandling    = NullValueHandling.Include,
            DefaultValueHandling = DefaultValueHandling.Include
        };

        // ── Save ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Serializes an object to JSON and saves it to disk.
        /// Creates the tool folder automatically if it doesn't exist.
        /// Uses atomic write with backup — safe to call from concurrent actions.
        ///
        /// Example:
        ///   await OSWData.SaveAsync("Achievements", "progress", progressObject);
        /// </summary>
        public static async Task SaveAsync<T>(string toolName, string fileName, T data)
        {
            FileManager.EnsureToolFolder(toolName);
            string path    = FileManager.GetFilePath(toolName, fileName);
            string content = JsonConvert.SerializeObject(data, _settings);
            await SafeWriter.WriteAsync(path, content);
        }

        /// <summary>
        /// Synchronous version of SaveAsync.
        /// Use this when you cannot await (e.g. inside a non-async method).
        ///
        /// Example:
        ///   OSWData.Save("VendingMenu", "inventory", itemList);
        /// </summary>
        public static void Save<T>(string toolName, string fileName, T data)
        {
            SaveAsync(toolName, fileName, data).GetAwaiter().GetResult();
        }

        // ── Load ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Loads and deserializes a JSON file.
        /// Returns null if the file does not exist.
        ///
        /// Example:
        ///   var progress = OSWData.Load("Achievements", "progress", (UserProgress)null);
        ///   if (progress == null) progress = new UserProgress();
        /// </summary>
        public static T Load<T>(string toolName, string fileName)
        {
            string path = FileManager.GetFilePath(toolName, fileName);
            if (!File.Exists(path)) return default(T);

            string content = File.ReadAllText(path);
            return JsonConvert.DeserializeObject<T>(content, _settings);
        }

        /// <summary>
        /// Loads a file and returns the provided default value if the file doesn't exist.
        /// Eliminates the null-check at the call site.
        ///
        /// Example:
        ///   var items = OSWData.LoadOrDefault("VendingMenu", "inventory", new List&lt;VendingItem&gt;());
        /// </summary>
        public static T LoadOrDefault<T>(string toolName, string fileName, T defaultValue)
        {
            T result = Load<T>(toolName, fileName);
            // For reference types, default(T) is null — return defaultValue instead.
            if (result == null) return defaultValue;
            return result;
        }

        // ── Exists / Delete ───────────────────────────────────────────────────────

        /// <summary>Returns true if a data file exists for the given tool and file name.</summary>
        public static bool Exists(string toolName, string fileName)
        {
            return File.Exists(FileManager.GetFilePath(toolName, fileName));
        }

        /// <summary>
        /// Deletes a data file and its .bak backup if they exist.
        /// Does nothing if the file is not found.
        /// </summary>
        public static void Delete(string toolName, string fileName)
        {
            string path = FileManager.GetFilePath(toolName, fileName);
            if (File.Exists(path)) File.Delete(path);

            string bak = FileManager.GetBackupPath(path);
            if (File.Exists(bak)) File.Delete(bak);
        }

        // ── Backup ────────────────────────────────────────────────────────────────

        /// <summary>
        /// Restores the .bak backup over the main file.
        /// Returns true if a backup was found and restored.
        /// </summary>
        public static bool RestoreBackup(string toolName, string fileName)
        {
            return SafeWriter.RestoreBackup(FileManager.GetFilePath(toolName, fileName));
        }

        // ── Path Helpers ──────────────────────────────────────────────────────────

        /// <summary>Returns the full path to a data file (may or may not exist yet).</summary>
        public static string GetFilePath(string toolName, string fileName)
        {
            return FileManager.GetFilePath(toolName, fileName);
        }

        /// <summary>Returns the folder where a tool's data files are stored.</summary>
        public static string GetDataFolder(string toolName)
        {
            return FileManager.GetToolFolder(toolName);
        }

        /// <summary>Returns all saved .json file paths for a tool.</summary>
        public static IEnumerable<string> GetAllSavedFiles(string toolName)
        {
            return FileManager.GetAllFiles(toolName);
        }
    }
}

////SafeWriter.cs//
/// using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OSWTools.Data
{
    /// <summary>
    /// Internal helper that writes JSON files atomically and safely.
    ///
    /// ATOMIC WRITE STRATEGY:
    ///   1. Write content to a .tmp file.
    ///   2. Back up the existing file to .bak.
    ///   3. Move .tmp over the target — File.Move is atomic on the same drive.
    ///
    /// PER-FILE LOCKING:
    ///   Each file path gets its own SemaphoreSlim(1,1) so concurrent writes
    ///   to different files don't block each other unnecessarily.
    ///
    /// This class is internal — your tools use OSWData, not SafeWriter directly.
    /// </summary>
    internal static class SafeWriter
    {
        // One lock per file path.
        private static readonly Dictionary<string, SemaphoreSlim> _locks
            = new Dictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _lockDictLock = new object();

        // ── Write ─────────────────────────────────────────────────────────────────

        /// <summary>Writes content to a file atomically. Creates the file if it doesn't exist.</summary>
        public static async Task WriteAsync(string filePath, string content)
        {
            SemaphoreSlim semaphore = GetLock(filePath);
            await semaphore.WaitAsync();
            try
            {
                await WriteAtomicAsync(filePath, content);
            }
            finally
            {
                semaphore.Release();
            }
        }

        /// <summary>Synchronous version. Prefer WriteAsync in most cases.</summary>
        public static void Write(string filePath, string content)
        {
            WriteAsync(filePath, content).GetAwaiter().GetResult();
        }

        // ── Read ──────────────────────────────────────────────────────────────────

        /// <summary>Reads the file content. Returns null if the file does not exist.</summary>
        public static async Task<string> ReadAsync(string filePath)
        {
            if (!File.Exists(filePath)) return null;

            SemaphoreSlim semaphore = GetLock(filePath);
            await semaphore.WaitAsync();
            try
            {
                return await ReadAllTextAsync(filePath);
            }
            finally
            {
                semaphore.Release();
            }
        }

        // ── Backup / Restore ──────────────────────────────────────────────────────

        /// <summary>
        /// Restores the .bak backup file over the main file if a backup exists.
        /// Returns true if a backup was found and restored.
        /// </summary>
        public static bool RestoreBackup(string filePath)
        {
            string bakPath = FileManager.GetBackupPath(filePath);
            if (!File.Exists(bakPath)) return false;

            SemaphoreSlim semaphore = GetLock(filePath);
            semaphore.Wait();
            try
            {
                File.Copy(bakPath, filePath, overwrite: true);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
            finally
            {
                semaphore.Release();
            }
        }

        // ── Internal ──────────────────────────────────────────────────────────────

        private static async Task WriteAtomicAsync(string filePath, string content)
        {
            string tmpPath = FileManager.GetTempPath(filePath);
            string bakPath = FileManager.GetBackupPath(filePath);

            // Step 1: Write to .tmp
            byte[] bytes = Encoding.UTF8.GetBytes(content);
            using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await fs.WriteAsync(bytes, 0, bytes.Length);
                await fs.FlushAsync();
            }

            // Step 2: Back up the current file if it exists
            if (File.Exists(filePath))
                File.Copy(filePath, bakPath, overwrite: true);

            // Step 3: Move .tmp to final path (atomic on same drive)
            File.Delete(filePath);
            File.Move(tmpPath, filePath);
        }

        // File.ReadAllTextAsync doesn't exist in net472 — use StreamReader
        private static async Task<string> ReadAllTextAsync(string filePath)
        {
            using (StreamReader sr = new StreamReader(filePath, Encoding.UTF8))
            {
                return await sr.ReadToEndAsync();
            }
        }

        private static SemaphoreSlim GetLock(string filePath)
        {
            lock (_lockDictLock)
            {
                SemaphoreSlim sem;
                if (!_locks.TryGetValue(filePath, out sem))
                {
                    sem = new SemaphoreSlim(1, 1);
                    _locks[filePath] = sem;
                }
                return sem;
            }
        }
    }
}
//////// Extensions Folder
/// DonationExtensions.cs//
/// using System;

namespace OSWTools
{
    /// <summary>
    /// Donation event helpers — flexible arg reading and platform detection.
    ///
    /// Donation events in Streamer.bot come from many different services
    /// (Streamlabs, StreamElements, Ko-fi, DonorDrive, FourthWall, TipeeeStream,
    /// Pally.gg) each with their own arg naming conventions. These helpers
    /// normalise all of that behind a single consistent API.
    ///
    /// TYPICAL USAGE in a donation handler action:
    ///
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   string donor    = lib.GetDonorName();
    ///   decimal amount  = lib.GetDonationAmount();
    ///   string currency = lib.GetDonationCurrency();
    ///   string platform = lib.GetDonationServiceName();
    ///   string pic      = lib.GetDonationProfilePicture(donor);
    ///
    ///   // Resolve which streaming platform the donor belongs to
    ///   string streamPlatform = lib.ResolveUserPlatform(donor, "OSUP_SAS_Progress");
    /// </summary>
    public partial class OSWLib
    {
        // ── Flexible arg reading ──────────────────────────────────────────────────

        /// <summary>
        /// Tries a list of arg names in order and returns the first non-empty string
        /// value found. Returns fallback if none are present.
        ///
        /// USAGE:
        ///   string name = lib.GetFlexibleArg(
        ///       new[] { "donorName", "userName", "displayName", "from" }, "Anonymous");
        /// </summary>
        public string GetFlexibleArg(string[] possibleNames, string fallback = "")
        {
            if (possibleNames == null) return fallback;
            foreach (string name in possibleNames)
            {
                try
                {
                    string value;
                    if (_CPH.TryGetArg(name, out value) && !string.IsNullOrWhiteSpace(value))
                        return value.Trim();
                }
                catch { }
            }
            return fallback;
        }

        /// <summary>
        /// Tries a list of arg names in order and returns the first valid decimal
        /// value found. Falls back to string parsing if the typed read fails.
        /// Returns fallback if nothing parses.
        ///
        /// USAGE:
        ///   decimal amount = lib.GetFlexibleDecimal(
        ///       new[] { "amount", "donorAmount", "tipAmount" }, 0m);
        /// </summary>
        public decimal GetFlexibleDecimal(string[] possibleNames, decimal fallback = 0m)
        {
            if (possibleNames == null) return fallback;
            foreach (string name in possibleNames)
            {
                try
                {
                    decimal value;
                    if (_CPH.TryGetArg(name, out value))
                        return value;

                    string strValue;
                    if (_CPH.TryGetArg(name, out strValue) && !string.IsNullOrWhiteSpace(strValue))
                    {
                        decimal parsed;
                        if (decimal.TryParse(strValue,
                            System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out parsed))
                            return parsed;
                    }
                }
                catch { }
            }
            return fallback;
        }

        // ── Donor info ────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the donor's name from the current event args.
        /// Tries: donorName, userName, displayName, from, donationFrom, name, user.
        /// Returns "Anonymous" if none are present.
        /// </summary>
        public string GetDonorName()
        {
            return GetFlexibleArg(
                new[] { "donorName", "userName", "displayName", "from",
                        "donationFrom", "tipUsername", "tipDisplayName",
                        "fw.username", "charityDonationFrom", "name", "user" },
                "Anonymous");
        }

        /// <summary>
        /// Returns the donation amount from the current event args.
        /// Tries: amount, donorAmount, donationAmount, tipAmount,
        ///        charityDonationAmount, tipNetAmount, fw.amount.
        /// Returns 0 if not found.
        /// </summary>
        public decimal GetDonationAmount()
        {
            return GetFlexibleDecimal(
                new[] { "amount", "donorAmount", "donationAmount", "tipAmount",
                        "charityDonationAmount", "tipNetAmount" });
        }

        /// <summary>
        /// Returns the donation currency code (e.g. "USD", "GBP").
        /// Tries: currency, donationCurrency, currencyCode.
        /// Defaults to "USD" if not found.
        /// </summary>
        public string GetDonationCurrency()
        {
            string code = GetFlexibleArg(
                new[] { "currency", "donationCurrency", "currencyCode" }, "");
            return string.IsNullOrWhiteSpace(code) ? "USD" : code.Trim().ToUpperInvariant();
        }

        /// <summary>
        /// Returns the name of the donation service that triggered this event
        /// (e.g. "Streamlabs", "Ko-Fi", "DonorDrive", "FourthWall").
        ///
        /// First checks the event type directly, then falls back to arg heuristics
        /// from the Donation Tracker's detection logic.
        /// Returns "Unknown" if it cannot be determined.
        /// </summary>
        public string GetDonationServiceName()
        {
            // Detect via arg heuristics — works across all SB versions without
            // requiring EventType enum values that may not exist in all builds.
            try
            {
                string dummy;
                decimal dummyD;

                if (_CPH.TryGetArg("donorName",       out dummy) ||
                    _CPH.TryGetArg("donorAmount",      out dummyD))
                    return "DonorDrive";

                if (_CPH.TryGetArg("donationFrom",     out dummy) ||
                    _CPH.TryGetArg("donationAmount",   out dummyD))
                    return "Streamlabs";

                if (_CPH.TryGetArg("from",             out dummy) &&
                    _CPH.TryGetArg("messageId",        out dummy))
                    return "Ko-Fi";

                if (_CPH.TryGetArg("tipAvatar",        out dummy) ||
                    _CPH.TryGetArg("tipId",            out dummy))
                    return "StreamElements";

                if (_CPH.TryGetArg("fw.username",      out dummy))
                    return "FourthWall";

                if (_CPH.TryGetArg("avatar",           out dummy) &&
                    !_CPH.TryGetArg("donorAvatarUrl",  out dummy))
                    return "TipeeeStream";

                string source;
                if (_CPH.TryGetArg("__source", out source) && !string.IsNullOrWhiteSpace(source))
                    return source;
            }
            catch { }

            return "Unknown";
        }

        /// <summary>
        /// Returns a profile picture URL for the donor by name.
        /// Does NOT call any API — only reads from stored user vars across all
        /// three platforms. Wraps GetProfilePictureFromUserVars().
        ///
        /// Returns empty string if the donor is not a known viewer.
        /// </summary>
        public string GetDonationProfilePicture(string donorName)
        {
            // Try flexible arg first (some services provide avatar in the event)
            string fromArgs = GetFlexibleArg(
                new[] { "profileImage", "profileImageUrl", "donorAvatarUrl",
                        "avatarUrl", "avatar", "tipAvatar", "fw.buyer_avatar_url" }, "");

            if (!string.IsNullOrWhiteSpace(fromArgs))
                return fromArgs;

            // Fall back to stored user vars
            return GetProfilePictureFromUserVars(donorName);
        }
    }
}

//// KickExtensions.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Kick-specific helper methods.
    ///
    /// IMPORTANT — Kick profile pictures require a setup step.
    /// Before calling GetKickProfilePicture(), your Streamer.bot action must
    /// include the built-in sub-action:
    ///   Kick → User → Get User Info for Target
    ///
    /// That populates the following args which these helpers then read:
    ///   "targetUserId"                    — Kick user ID
    ///   "targetUserProfileImageUrl"       — plain profile image URL
    ///   "targetUserProfileImageUrlEscaped"— URL-encoded fallback
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   // In your action, add "Kick → User → Get User Info for Target" FIRST
    ///   string pic = lib.GetKickProfilePicture();
    /// </summary>
    public partial class OSWLib
    {
        // ── Profile ───────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the profile image URL for the current Kick event's user.
        /// Requires "Kick → User → Get User Info for Target" to have run first.
        /// Also stores the result in the user's persisted var "targetUserPic".
        /// Returns empty string if the URL is not available.
        /// </summary>
        public string GetKickProfilePicture()
        {
            try
            {
                // Get user ID — try targetUserId first, fall back to userId
                string userId;
                if (!_CPH.TryGetArg("targetUserId", out userId) || string.IsNullOrWhiteSpace(userId))
                    _CPH.TryGetArg("userId", out userId);

                if (string.IsNullOrWhiteSpace(userId))
                {
                    LogWarn("GetKickProfilePicture: missing targetUserId/userId arg. " +
                            "Add 'Kick → User → Get User Info for Target' before this action.");
                    return string.Empty;
                }

                // Get URL — try plain first, fall back to escaped
                string rawUrl;
                if (!_CPH.TryGetArg("targetUserProfileImageUrl", out rawUrl) || string.IsNullOrWhiteSpace(rawUrl))
                    _CPH.TryGetArg("targetUserProfileImageUrlEscaped", out rawUrl);

                if (string.IsNullOrWhiteSpace(rawUrl))
                {
                    LogWarn("GetKickProfilePicture: profile image URL was empty for userId '" + userId + "'. " +
                            "Ensure 'Kick → User → Get User Info for Target' ran successfully.");
                    return string.Empty;
                }

                string safeUrl = Utilities.ProfileHelper.StripSurrogates(rawUrl);

                // Persist for future use
                _CPH.SetKickUserVarById(userId, "targetUserPic", safeUrl, true);

                return safeUrl;
            }
            catch
            {
                LogWarn("GetKickProfilePicture failed.");
                return string.Empty;
            }
        }

        /// <summary>
        /// Returns the Kick user ID from the current event args.
        /// Tries "targetUserId" first, then "userId".
        /// Returns empty string if not present.
        /// </summary>
        public string GetKickUserId()
        {
            try
            {
                string userId;
                if (!_CPH.TryGetArg("targetUserId", out userId) || string.IsNullOrWhiteSpace(userId))
                    _CPH.TryGetArg("userId", out userId);
                return userId ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>
        /// Returns the display name of the current Kick event's user.
        /// Returns empty string if not present in args.
        /// </summary>
        public string GetKickDisplayName()
        {
            try
            {
                string name;
                if (!_CPH.TryGetArg("userName", out name) || string.IsNullOrWhiteSpace(name))
                    _CPH.TryGetArg("user", out name);
                return name ?? string.Empty;
            }
            catch { return string.Empty; }
        }
    }
}

//// MerchExtensions.cs//
/// using System;

namespace OSWTools
{
    /// <summary>
    /// Merch purchase event helpers.
    ///
    /// Merch events come from FourthWall, Shopify, StreamElements, Streamlabs,
    /// and Ko-fi Shop — all with different arg names for the same concepts.
    /// These helpers normalise them into a single consistent API.
    ///
    /// TYPICAL USAGE in a merch purchase handler action:
    ///
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   string buyer    = lib.GetMerchBuyerName();
    ///   string product  = lib.GetMerchProductName();
    ///   string service  = lib.GetMerchServiceName();
    ///
    ///   // Resolve which streaming platform the buyer belongs to
    ///   string platform = lib.ResolveUserPlatform(buyer, "OSUP_SAS_Progress");
    ///   string pic      = lib.GetProfilePictureFromUserVars(buyer);
    /// </summary>
    public partial class OSWLib
    {
        // ── Merch buyer ───────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the buyer's name from the current merch purchase event args.
        ///
        /// Service → arg used:
        ///   FourthWall       → fw.username
        ///   Shopify          → shopify.name
        ///   StreamElements   → merchUsername
        ///   Streamlabs       → merchandiseFrom
        ///   Ko-fi Shop       → from
        /// </summary>
        public string GetMerchBuyerName()
        {
            // Try service-specific args in the most likely order
            return GetFlexibleArg(
                new[] { "fw.username", "shopify.name", "merchUsername",
                        "merchandiseFrom", "from", "userName", "user" },
                string.Empty);
        }

        // ── Merch product ─────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the product/item name from the current merch purchase event args.
        ///
        /// Service → arg used:
        ///   FourthWall       → fw.variants[#].name
        ///   Shopify          → shopify.line_items[#].name
        ///   StreamElements   → itemName
        ///   Streamlabs       → itemName
        ///   Ko-fi Shop       → productName
        /// </summary>
        public string GetMerchProductName()
        {
            return GetFlexibleArg(
                new[] { "fw.variants[#].name", "shopify.line_items[#].name",
                        "itemName", "productName", "product" },
                string.Empty);
        }

        // ── Merch service ─────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the name of the merch service that triggered this event
        /// (e.g. "FourthWall", "Shopify", "StreamElements", "Streamlabs", "Ko-fi").
        ///
        /// Checks the event type first, then falls back to arg heuristics.
        /// Returns "Unknown" if it cannot be determined.
        /// </summary>
        public string GetMerchServiceName()
        {
            // Detect via arg heuristics — works across all SB versions without
            // requiring EventType enum values that may not exist in all builds.
            try
            {
                string dummy;
                if (_CPH.TryGetArg("fw.username",                out dummy)) return "FourthWall";
                if (_CPH.TryGetArg("shopify.line_items[#].name", out dummy)) return "Shopify";
                if (_CPH.TryGetArg("merchUsername",              out dummy)) return "StreamElements";
                if (_CPH.TryGetArg("merchandiseFrom",            out dummy)) return "Streamlabs";
            }
            catch { }

            return "Unknown";
        }

        // ── FourthWall specifics ──────────────────────────────────────────────────

        /// <summary>
        /// Returns the buyer's avatar URL from a FourthWall order event.
        /// Returns empty string if not available.
        /// </summary>
        public string GetFourthWallBuyerAvatar()
        {
            return GetFlexibleArg(new[] { "fw.buyer_avatar_url" }, string.Empty);
        }

        /// <summary>
        /// Returns the buyer's email from a FourthWall order event.
        /// Returns empty string if not available.
        /// </summary>
        public string GetFourthWallBuyerEmail()
        {
            return GetFlexibleArg(new[] { "fw.buyer_email" }, string.Empty);
        }

        /// <summary>
        /// Returns the order total amount from a FourthWall event.
        /// Returns 0 if not available.
        /// </summary>
        public decimal GetFourthWallOrderAmount()
        {
            return GetFlexibleDecimal(new[] { "fw.amount", "fw.total" }, 0m);
        }
    }
}

////ObsExtensions.cs//
/// using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OSWTools
{
    /// <summary>
    /// OBS WebSocket helper methods.
    ///
    /// All methods use CPH.ObsSendRaw() to talk to OBS via WebSocket.
    /// They are safe to call even when OBS is not connected — they return
    /// sensible defaults and log a warning instead of throwing.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   // Scene management
    ///   string scene = lib.ObsGetCurrentScene();
    ///   bool   exists = lib.ObsSceneExists("My Scene");
    ///   lib.ObsCreateScene("My Scene");
    ///
    ///   // Source management
    ///   bool   found = lib.ObsSourceExistsInScene("My Scene", "My Source");
    ///   int    id    = lib.ObsGetSceneItemId("My Scene", "My Source");
    ///   lib.ObsCreateMediaSource("My Scene", "My Source", @"C:\video.mp4");
    ///   lib.ObsCreateBrowserSource("My Scene", "My Source", "http://localhost:1234");
    ///   lib.ObsCreateColorSource("My Scene", "Background", "#1C1C1C");
    ///
    ///   // Transforms
    ///   var t = lib.ObsGetSceneItemTransform("My Scene", itemId);
    ///   double x = t.PositionX;
    ///
    ///   // Move Source filters (requires OBS Move Source Filter plugin)
    ///   lib.ObsCreateMoveFilter("My Scene", "To Target", "My Source",
    ///       posX: 100, posY: 200, scaleX: 1.0, scaleY: 1.0,
    ///       width: 1920, height: 1080, rotation: 0, durationMs: 2000);
    ///   lib.ObsUpdateMoveFilter("My Scene", "To Target", posX: 100, posY: 200, durationMs: 2000);
    ///   lib.ObsEnsureMoveFilter(...);   // create only if not already present
    /// </summary>
    public partial class OSWLib
    {
        // ── Scene management ──────────────────────────────────────────────────────

        /// <summary>Returns the name of the currently active OBS scene.</summary>
        public string ObsGetCurrentScene()
        {
            try { return _CPH.ObsGetCurrentScene(); }
            catch
            {
                LogWarn("ObsGetCurrentScene failed.");
                return string.Empty;
            }
        }

        /// <summary>Returns true if a scene with the given name exists in OBS.</summary>
        public bool ObsSceneExists(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName)) return false;
            try
            {
                string json = _CPH.ObsSendRaw("GetSceneList", "{}", 0);
                JObject response = JsonConvert.DeserializeObject<JObject>(json);
                JArray scenes = response["scenes"] as JArray;
                if (scenes == null) return false;
                foreach (JToken scene in scenes)
                    if (string.Equals(scene["sceneName"]?.ToString(), sceneName, StringComparison.Ordinal))
                        return true;
                return false;
            }
            catch
            {
                LogWarn("ObsSceneExists failed for: " + sceneName);
                return false;
            }
        }

        /// <summary>
        /// Creates a new scene in OBS. Does nothing if the scene already exists.
        /// </summary>
        public void ObsCreateScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName)) return;
            if (ObsSceneExists(sceneName)) return;
            try
            {
                _CPH.ObsSendRaw("CreateScene",
                    "{\"sceneName\":\"" + Esc(sceneName) + "\"}", 0);
                LogInfo("OBS scene created: " + sceneName);
            }
            catch { LogWarn("ObsCreateScene failed for: " + sceneName); }
        }

        // ── Source / item management ──────────────────────────────────────────────

        /// <summary>
        /// Returns true if a source with the given name exists directly in the scene.
        /// Does NOT search nested scenes — use ObsGetSceneItemId for recursive lookup.
        /// </summary>
        public bool ObsSourceExistsInScene(string sceneName, string sourceName)
        {
            return ObsGetSceneItemId(sceneName, sourceName, recursive: false) != -1;
        }

        /// <summary>
        /// Returns the sceneItemId for a source in a scene.
        /// When recursive is true (default), searches nested scenes as well.
        /// Returns -1 if not found.
        /// </summary>
        public int ObsGetSceneItemId(string sceneName, string sourceName, bool recursive = true)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || string.IsNullOrWhiteSpace(sourceName))
                return -1;
            try
            {
                return ObsGetSceneItemIdInternal(sceneName, sourceName, recursive);
            }
            catch
            {
                LogWarn("ObsGetSceneItemId failed — scene: " + sceneName + " source: " + sourceName);
                return -1;
            }
        }

        private int ObsGetSceneItemIdInternal(string sceneName, string sourceName, bool recursive)
        {
            string json = _CPH.ObsSendRaw("GetSceneItemList",
                "{\"sceneName\":\"" + Esc(sceneName) + "\"}", 0);
            if (string.IsNullOrWhiteSpace(json)) return -1;

            JObject response = JsonConvert.DeserializeObject<JObject>(json);
            JArray items = response["sceneItems"] as JArray;
            if (items == null) return -1;

            foreach (JToken item in items)
            {
                if (string.Equals(item["sourceName"]?.ToString(), sourceName, StringComparison.Ordinal))
                    return Convert.ToInt32(item["sceneItemId"]);

                if (recursive && string.Equals(item["sourceType"]?.ToString(), "scene", StringComparison.OrdinalIgnoreCase))
                {
                    int nested = ObsGetSceneItemIdInternal(item["sourceName"].ToString(), sourceName, recursive);
                    if (nested != -1) return nested;
                }
            }
            return -1;
        }

        /// <summary>
        /// Creates a media (video/gif) source in a scene using ffmpeg_source.
        /// Does nothing if the source already exists in the scene.
        /// </summary>
        public void ObsCreateMediaSource(string sceneName, string sourceName, string filePath, bool looping = true)
        {
            if (ObsSourceExistsInScene(sceneName, sourceName)) return;
            try
            {
                string escaped = filePath.Replace("\\", "\\\\");
                string json = "{\"sceneName\":\"" + Esc(sceneName) + "\"," +
                              "\"inputName\":\"" + Esc(sourceName) + "\"," +
                              "\"inputKind\":\"ffmpeg_source\"," +
                              "\"inputSettings\":{" +
                              "\"local_file\":\"" + escaped + "\"," +
                              "\"looping\":" + (looping ? "true" : "false") + "," +
                              "\"is_local_file\":true}," +
                              "\"sceneItemEnabled\":true}";
                _CPH.ObsSendRaw("CreateInput", json, 0);
                LogInfo("OBS media source created: " + sourceName + " in " + sceneName);
            }
            catch { LogWarn("ObsCreateMediaSource failed — " + sourceName); }
        }

        /// <summary>
        /// Creates a browser source in a scene.
        /// Does nothing if the source already exists in the scene.
        /// </summary>
        public void ObsCreateBrowserSource(string sceneName, string sourceName, string url,
            int width = 1920, int height = 1080)
        {
            if (ObsSourceExistsInScene(sceneName, sourceName)) return;
            try
            {
                string json = "{\"sceneName\":\"" + Esc(sceneName) + "\"," +
                              "\"inputName\":\"" + Esc(sourceName) + "\"," +
                              "\"inputKind\":\"browser_source\"," +
                              "\"inputSettings\":{" +
                              "\"url\":\"" + Esc(url) + "\"," +
                              "\"width\":" + width + "," +
                              "\"height\":" + height + "}," +
                              "\"sceneItemEnabled\":true}";
                _CPH.ObsSendRaw("CreateInput", json, 0);
                LogInfo("OBS browser source created: " + sourceName + " in " + sceneName);
            }
            catch { LogWarn("ObsCreateBrowserSource failed — " + sourceName); }
        }

        /// <summary>
        /// Creates a color source in a scene.
        /// Does nothing if the source already exists in the scene.
        /// colorHex is a standard hex string e.g. "#1C1C1C".
        /// </summary>
        public void ObsCreateColorSource(string sceneName, string sourceName, string colorHex = "#000000",
            int width = 1920, int height = 1080)
        {
            if (ObsSourceExistsInScene(sceneName, sourceName)) return;
            try
            {
                // OBS color format is ABGR as a uint
                uint obsColor = HexToObsColor(colorHex);
                string json = "{\"sceneName\":\"" + Esc(sceneName) + "\"," +
                              "\"inputName\":\"" + Esc(sourceName) + "\"," +
                              "\"inputKind\":\"color_source_v3\"," +
                              "\"inputSettings\":{" +
                              "\"color\":" + obsColor + "," +
                              "\"width\":" + width + "," +
                              "\"height\":" + height + "}," +
                              "\"sceneItemEnabled\":true}";
                _CPH.ObsSendRaw("CreateInput", json, 0);
                LogInfo("OBS color source created: " + sourceName + " in " + sceneName);
            }
            catch { LogWarn("ObsCreateColorSource failed — " + sourceName); }
        }

        // ── Scene item transforms ─────────────────────────────────────────────────

        /// <summary>
        /// Holds the key transform properties of an OBS scene item.
        /// All values default to 0 if the transform could not be read.
        /// </summary>
        public class ObsTransform
        {
            public double PositionX { get; set; }
            public double PositionY { get; set; }
            public double Width     { get; set; }
            public double Height    { get; set; }
            public double ScaleX    { get; set; }
            public double ScaleY    { get; set; }
            public double Rotation  { get; set; }
            public int    Alignment { get; set; }
        }

        /// <summary>
        /// Returns the transform data for a scene item by its sceneItemId.
        /// Returns a zeroed ObsTransform if the call fails.
        /// </summary>
        public ObsTransform ObsGetSceneItemTransform(string sceneName, int sceneItemId)
        {
            try
            {
                string json = _CPH.ObsSendRaw("GetSceneItemTransform",
                    "{\"sceneName\":\"" + Esc(sceneName) + "\",\"sceneItemId\":" + sceneItemId + "}", 0);
                JObject response = JsonConvert.DeserializeObject<JObject>(json);
                Dictionary<string, object> t = response["sceneItemTransform"]
                    ?.ToObject<Dictionary<string, object>>();
                if (t == null) return new ObsTransform();

                return new ObsTransform
                {
                    PositionX = GetDouble(t, "positionX"),
                    PositionY = GetDouble(t, "positionY"),
                    Width     = GetDouble(t, "width"),
                    Height    = GetDouble(t, "height"),
                    ScaleX    = GetDouble(t, "scaleX"),
                    ScaleY    = GetDouble(t, "scaleY"),
                    Rotation  = GetDouble(t, "rotation"),
                    Alignment = (int)GetDouble(t, "alignment")
                };
            }
            catch
            {
                LogWarn("ObsGetSceneItemTransform failed — scene: " + sceneName + " id: " + sceneItemId);
                return new ObsTransform();
            }
        }

        // ── Move Source filters ───────────────────────────────────────────────────
        // Requires the OBS Move Source Filter plugin to be installed.

        /// <summary>
        /// Creates a Move Source filter on a scene/source if it doesn't already exist.
        /// Use ObsEnsureMoveFilter when you want create-or-skip behaviour.
        /// </summary>
        public void ObsCreateMoveFilter(string sourceName, string filterName, string targetSource,
            double posX, double posY, double scaleX, double scaleY,
            double width, double height, double rotation, int durationMs)
        {
            try
            {
                var settings = new Dictionary<string, object>
                {
                    { "source",   targetSource },
                    { "pos",      new { x = posX,   y = posY   } },
                    { "scale",    new { x = scaleX, y = scaleY } },
                    { "rot",      rotation },
                    { "duration", durationMs },
                    { "bounds",   new { x = width,  y = height } }
                };

                string json = JsonConvert.SerializeObject(new
                {
                    sourceName   = sourceName,
                    filterName   = filterName,
                    filterKind   = "move_source_filter",
                    filterSettings = settings
                });

                _CPH.ObsSendRaw("CreateSourceFilter", json, 0);
                LogInfo("OBS move filter created: " + filterName + " on " + sourceName);
            }
            catch { LogWarn("ObsCreateMoveFilter failed — " + filterName + " on " + sourceName); }
        }

        /// <summary>
        /// Creates a Move Source filter only if one with that name doesn't already exist.
        /// This is the safe "ensure it exists" version — idempotent, call freely.
        /// </summary>
        public void ObsEnsureMoveFilter(string sourceName, string filterName, string targetSource,
            double posX, double posY, double scaleX, double scaleY,
            double width, double height, double rotation, int durationMs)
        {
            if (ObsFilterExists(sourceName, filterName)) return;
            ObsCreateMoveFilter(sourceName, filterName, targetSource,
                posX, posY, scaleX, scaleY, width, height, rotation, durationMs);
        }

        /// <summary>
        /// Updates the position, scale, and duration of an existing Move Source filter.
        /// Uses the transform_text format expected by the Move Source Filter plugin.
        /// </summary>
        public void ObsUpdateMoveFilter(string sourceName, string filterName,
            double posX, double posY, double scaleX = 1.0, double scaleY = 1.0,
            double rotation = 0, int durationMs = 2000)
        {
            try
            {
                string transformText = string.Format(
                    "pos: x {0} y {1} rot: {2} scale: x {3} y {4} crop: l 0 t 0 r 0 b 0",
                    posX, posY,
                    rotation.ToString("F1"),
                    scaleX.ToString("F3"),
                    scaleY.ToString("F3"));

                string json = JsonConvert.SerializeObject(new
                {
                    sourceName     = sourceName,
                    filterName     = filterName,
                    filterSettings = new
                    {
                        transform_text = transformText,
                        duration       = durationMs
                    }
                });

                _CPH.ObsSendRaw("SetSourceFilterSettings", json, 0);
            }
            catch { LogWarn("ObsUpdateMoveFilter failed — " + filterName + " on " + sourceName); }
        }

        /// <summary>
        /// Returns true if a filter with the given name exists on the source.
        /// </summary>
        public bool ObsFilterExists(string sourceName, string filterName)
        {
            try
            {
                string json = _CPH.ObsSendRaw("GetSourceFilterList",
                    "{\"sourceName\":\"" + Esc(sourceName) + "\"}", 0);
                JObject response = JsonConvert.DeserializeObject<JObject>(json);
                JArray filters = response["filters"] as JArray;
                if (filters == null) return false;
                foreach (JToken f in filters)
                    if (string.Equals(f["filterName"]?.ToString(), filterName, StringComparison.Ordinal))
                        return true;
                return false;
            }
            catch { return false; }
        }

        // ── Internal helpers ──────────────────────────────────────────────────────

        /// <summary>Escapes a string for use inside a JSON string literal.</summary>
        private string Esc(string s)
        {
            return (s ?? string.Empty)
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");
        }

        /// <summary>Safely reads a double from a string-keyed dictionary.</summary>
        private double GetDouble(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToDouble(v); }
            catch { return 0; }
        }

        /// <summary>
        /// Converts a CSS hex color (#RRGGBB or #AARRGGBB) to the ABGR uint
        /// format that OBS uses for color sources.
        /// </summary>
        private uint HexToObsColor(string hex)
        {
            try
            {
                hex = hex.TrimStart('#');
                if (hex.Length == 6) hex = "FF" + hex;       // add full alpha
                uint argb = Convert.ToUInt32(hex, 16);
                byte a = (byte)((argb >> 24) & 0xFF);
                byte r = (byte)((argb >> 16) & 0xFF);
                byte g = (byte)((argb >> 8)  & 0xFF);
                byte b = (byte)(argb          & 0xFF);
                return ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r; // ABGR
            }
            catch { return 0xFF000000; } // opaque black
        }
    }
}

// ═══════════════════════════════════════════════════════════════════
//  OSWTools — Extensions/PredictionExtensions.cs          DLL v1.1.0
//
//  Twitch Prediction wrappers for the partial OSWLib class.
//  Used in Phase 2 of OSW GIF Display (GIF Battle mode) and any
//  future tool that wants to create / resolve / cancel predictions.
//
//  WHY THIS IS IN THE DLL:
//    Prediction creation and resolution involves boilerplate: null
//    checks, reflection to read the returned prediction/outcome IDs
//    from SB's opaque return types, error handling, and debug logging.
//    Centralising this means all future tools get it for free.
//
//  PLACEMENT:
//    Extensions/ → partial OSWLib, CPH-dependent.
//    No csproj change needed — the existing wildcard glob picks it up.
//
//  ── IMPORTANT: VERIFY SIGNATURES AGAINST YOUR SB VERSION ─────────
//    Streamer.bot's CPH interface evolves between releases.
//    The method names and return types below match SB 0.2.x+.
//    If the compiler complains about a method not existing, check
//    SB's "Execute Code" editor autocomplete for the current names.
//
//  USAGE:
//    var lib = new OSWLib(CPH, "GIF Display");
//
//    // Create — returns null on failure
//    var pred = lib.TwitchCreatePrediction("Whose GIF wins?", "Pink Team", "Blue Team", 60);
//
//    // Resolve (pass the winning outcome ID from the prediction object)
//    bool ok = lib.TwitchResolvePrediction(pred.PredictionId, pred.Outcome1Id);
//
//    // Cancel
//    lib.TwitchCancelPrediction(pred.PredictionId);
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;
using OSWTools.Utilities;   // ReflectionHelper

namespace OSWTools
{
    public partial class OSWLib
    {
        // ── TwitchCreatePrediction ────────────────────────────────────
        /// <summary>
        /// Creates a Twitch Prediction with exactly two outcomes and
        /// returns a <see cref="TwitchPredictionResult"/> containing
        /// the prediction ID and the two outcome IDs.
        ///
        /// Returns <c>null</c> if creation failed (already active,
        /// API error, etc.).
        ///
        /// <para>Prediction colours are always:
        ///   Outcome 1 → Pink (BLUE in Twitch's API confusingly, but
        ///               displayed as PINK in the Twitch UI)
        ///   Outcome 2 → Blue
        /// </para>
        /// </summary>
        /// <param name="title">The question shown to viewers, max 45 chars.</param>
        /// <param name="outcome1">Label for the first option  (Pink side).</param>
        /// <param name="outcome2">Label for the second option (Blue side).</param>
        /// <param name="durationSeconds">How long the prediction stays open (1–1800).</param>
        public TwitchPredictionResult TwitchCreatePrediction(
            string title,
            string outcome1,
            string outcome2,
            int    durationSeconds)
        {
            try
            {
                // SB's CPH.TwitchPredictionCreate takes (title, outcomes, duration).
                // It returns an opaque object — we use ReflectionHelper to pull out
                // the IDs rather than casting to a specific type that may change.
                var outcomes = new List<string> { outcome1, outcome2 };
                var result   = _CPH.TwitchPredictionCreate(title, outcomes, durationSeconds);

                if (result == null)
                {
                    LogWarn("TwitchCreatePrediction: null returned from CPH — check if a prediction is already active.");
                    return null;
                }

                // The returned object has an "Id" for the prediction itself
                // and an "Outcomes" list, each with their own "Id".
                string predId = ReflectionHelper.GetString(result, "Id");
                if (string.IsNullOrEmpty(predId))
                {
                    // Some SB versions use lowercase "id"
                    predId = ReflectionHelper.GetString(result, "id");
                }

                if (string.IsNullOrEmpty(predId))
                {
                    LogError("TwitchCreatePrediction: could not read prediction ID from result object.");
                    return null;
                }

                // Outcomes is a collection — pull the first two IDs.
                // We try both "Outcomes" and "outcomes" for version safety.
                string outId1 = null, outId2 = null;

                var outcomeList = ReflectionHelper.GetString(result, "Outcomes");
                // ReflectionHelper works property-by-property, so we need a
                // dynamic approach to iterate the outcomes list.
                // Use the raw result object and extract via dynamic cast fallback.
                try
                {
                    dynamic dyn = result;
                    var outs = dyn.Outcomes;

                    int i = 0;
                    foreach (var o in outs)
                    {
                        if (i == 0) outId1 = ReflectionHelper.GetString(o, "Id");
                        if (i == 1) outId2 = ReflectionHelper.GetString(o, "Id");
                        i++;
                        if (i >= 2) break;
                    }
                }
                catch (Exception dynEx)
                {
                    // If dynamic access fails, log and continue — the prediction
                    // was still created, we just can't auto-resolve it later.
                    LogWarn("TwitchCreatePrediction: could not read outcome IDs — " + dynEx.Message);
                }

                LogDebug(string.Format(
                    "Prediction created | ID:{0} | Out1:{1} | Out2:{2}",
                    predId, outId1 ?? "?", outId2 ?? "?"
                ));

                return new TwitchPredictionResult
                {
                    PredictionId = predId,
                    Outcome1Id   = outId1,
                    Outcome2Id   = outId2
                };
            }
            catch (Exception ex)
            {
                LogError("TwitchCreatePrediction failed: " + ex.Message);
                return null;
            }
        }

        // ── TwitchResolvePrediction ───────────────────────────────────
        /// <summary>
        /// Resolves a Twitch Prediction, declaring the winning outcome.
        /// </summary>
        /// <param name="predictionId">The prediction ID from <see cref="TwitchCreatePrediction"/>.</param>
        /// <param name="winningId">The outcome ID (Outcome1Id or Outcome2Id) that won.</param>
        /// <returns>True on success, false if the call failed.</returns>
        // FIX: Bug #1 — Renamed parameter from "winngId" to "winningId".
        //      The old name was a typo, AND the log line on the original line 3000
        //      referenced "winningId" (correct spelling) which didn't match the
        //      parameter name "winngId", causing a CS0103 compile error.
        //      Now the parameter, null-check, method call, and log line all use
        //      the same corrected name: "winningId".
        public bool TwitchResolvePrediction(string predictionId, string winningId)
        {
            if (string.IsNullOrEmpty(predictionId) || string.IsNullOrEmpty(winningId))
            {
                LogWarn("TwitchResolvePrediction: predictionId or winningId is null/empty — skipping.");
                return false;
            }

            try
            {
                _CPH.TwitchPredictionResolve(predictionId, winningId);
                LogDebug("Prediction resolved | PredID:" + predictionId + " | Winner:" + winningId);
                return true;
            }
            catch (Exception ex)
            {
                LogError("TwitchResolvePrediction failed: " + ex.Message);
                return false;
            }
        }

        // ── TwitchCancelPrediction ────────────────────────────────────
        /// <summary>
        /// Cancels an active Twitch Prediction and refunds all points.
        /// Use this if a GIF Battle is aborted (e.g. !gifbattle cancel).
        /// </summary>
        /// <param name="predictionId">The prediction ID to cancel.</param>
        /// <returns>True on success, false if the call failed.</returns>
        public bool TwitchCancelPrediction(string predictionId)
        {
            if (string.IsNullOrEmpty(predictionId))
            {
                LogWarn("TwitchCancelPrediction: predictionId is null/empty — skipping.");
                return false;
            }

            try
            {
                _CPH.TwitchPredictionCancel(predictionId);
                LogDebug("Prediction cancelled | PredID:" + predictionId);
                return true;
            }
            catch (Exception ex)
            {
                LogError("TwitchCancelPrediction failed: " + ex.Message);
                return false;
            }
        }
    }

    // ═══════════════════════════════════════════════════════════════
    //  TwitchPredictionResult
    //  Carries the IDs needed to later resolve or cancel a prediction.
    //  Store this in a session global (serialised JSON) in SB so it
    //  survives between the battle-start action and the resolve action.
    //
    //  Example of storing it:
    //    lib.SetGlobal("gif_activePrediction",
    //        JsonHelper.Serialize(predResult), persisted: false);
    //
    //  Example of reading it back:
    //    var pred = JsonHelper.SafeDeserialize<TwitchPredictionResult>(
    //        lib.GetGlobalSession("gif_activePrediction", ""),
    //        null);
    // ═══════════════════════════════════════════════════════════════
    public class TwitchPredictionResult
    {
        /// <summary>The prediction's unique Twitch ID.</summary>
        public string PredictionId { get; set; }

        /// <summary>ID of the first outcome (Pink / Challenger A).</summary>
        public string Outcome1Id   { get; set; }

        /// <summary>ID of the second outcome (Blue / Challenger B).</summary>
        public string Outcome2Id   { get; set; }
    }
}


/////ProfilePictureExtensions.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Unified profile picture helper — detects the current platform automatically
    /// and calls the correct platform-specific method.
    ///
    /// This is the method to call from most actions. You don't need to know
    /// which platform triggered the event — just call GetProfilePicture().
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///   string pic = lib.GetProfilePicture();
    ///
    /// The result is also stored in the user's persisted var "targetUserPic"
    /// automatically by the underlying platform methods.
    ///
    /// For Kick: requires "Kick → User → Get User Info for Target" to have
    /// run earlier in the same action.
    /// </summary>
    public partial class OSWLib
    {
        /// <summary>
        /// Returns the profile image URL for the user in the current event.
        /// Detects the platform from event args and routes accordingly.
        ///
        /// Platform detection order (same as ProfileHelper.DetectPlatform):
        ///   1. "platform" arg override
        ///   2. "commandSource" arg
        ///   3. "userType" arg
        ///   4. Heuristics (YouTube URL args, Kick URL args)
        ///   5. Default → Twitch
        /// </summary>
        public string GetProfilePicture()
        {
            string platform = Utilities.ProfileHelper.DetectPlatform(
                name =>
                {
                    string val;
                    return _CPH.TryGetArg(name, out val) ? val : null;
                });

            switch (platform)
            {
                case "youtube": return GetYouTubeProfilePicture();
                case "kick":    return GetKickProfilePicture();
                default:        // twitch
                    string userId;
                    _CPH.TryGetArg("userId", out userId);
                    return !string.IsNullOrWhiteSpace(userId)
                        ? GetTwitchProfilePictureById(userId)
                        : GetTwitchProfilePictureFromArgs();
            }
        }

        /// <summary>
        /// Lazy profile picture fetch — only calls the platform API if "targetUserPic"
        /// is not already stored for this user. Use this in high-frequency handlers
        /// (like OnChatMessage) to avoid hammering the Twitch API every message.
        ///
        /// For Kick: still requires "Kick → User → Get User Info for Target" to have
        /// run first, since we can't pull Kick pictures on demand.
        /// </summary>
        public string GetProfilePictureIfMissing(string platform, string userName)
        {
            if (string.IsNullOrWhiteSpace(platform) || string.IsNullOrWhiteSpace(userName))
                return string.Empty;

            // Check stored var first
            string existing = GetUserVar<string>(platform, userName, "targetUserPic", string.Empty);
            if (!string.IsNullOrWhiteSpace(existing)) return existing;

            // Not stored — fetch
            switch (NormalisePlatform(platform))
            {
                case "youtube": return GetYouTubeProfilePicture();
                case "kick":    return GetKickProfilePicture();
                default:        return GetTwitchProfilePicture(userName);
            }
        }

        /// <summary>
        /// Looks up a stored profile picture for a username across all three
        /// platform user var stores. Does NOT call any API — purely reads stored vars.
        ///
        /// Useful when you have a donor name or merch buyer name from a third-party
        /// platform (DonorDrive, Ko-fi, etc.) and want to find their picture if they
        /// are a known viewer on any platform.
        ///
        /// Tries: Twitch → YouTube → Kick → Twitch ProfileImageUrl fallback.
        /// Returns empty string if not found anywhere.
        /// </summary>
        public string GetProfilePictureFromUserVars(string userName)
        {
            if (string.IsNullOrWhiteSpace(userName)) return string.Empty;

            string pic;

            try
            {
                pic = _CPH.GetTwitchUserVar<string>(userName, "targetUserPic", true);
                if (!string.IsNullOrWhiteSpace(pic)) return pic;
            }
            catch { }

            try
            {
                pic = _CPH.GetYouTubeUserVar<string>(userName, "targetUserPic", true);
                if (!string.IsNullOrWhiteSpace(pic)) return pic;
            }
            catch { }

            try
            {
                pic = _CPH.GetKickUserVar<string>(userName, "targetUserPic", true);
                if (!string.IsNullOrWhiteSpace(pic)) return pic;
            }
            catch { }

            // Last resort — check Twitch API-stored ProfileImageUrl
            try
            {
                pic = _CPH.GetTwitchUserVar<string>(userName, "ProfileImageUrl", true);
                if (!string.IsNullOrWhiteSpace(pic)) return pic;
            }
            catch { }

            return string.Empty;
        }

        /// <summary>
        /// Twitch profile picture fetch driven entirely by current event args.
        /// Uses "userName" arg to look up the user via the Twitch API.
        /// </summary>
        private string GetTwitchProfilePictureFromArgs()
        {
            try
            {
                string userName;
                if (!_CPH.TryGetArg("userName", out userName) || string.IsNullOrWhiteSpace(userName))
                {
                    LogWarn("GetProfilePicture (Twitch): missing userName arg.");
                    return string.Empty;
                }
                return GetTwitchProfilePicture(userName);
            }
            catch { return string.Empty; }
        }
    }
}

////TwitchExtensions.cs//
using System;
using Streamer.bot.Plugin.Interface.Model;

namespace OSWTools
{
    // =========================================================================
    //  TwitchRevenueSplit enum
    //  Defined at the namespace level (outside the class) so callers can write
    //  TwitchRevenueSplit.Standard instead of OSWLib.TwitchRevenueSplit.Standard.
    // =========================================================================

    /// <summary>
    /// Represents the revenue split tier between Twitch and the streamer.
    ///
    ///   Standard      → 50% streamer / 50% Twitch  (all Affiliates and Partners)
    ///   PartnerPlusL1 → 60% streamer / 40% Twitch  (requires 100+ paid sub points
    ///                     for 3 consecutive months)
    ///   PartnerPlusL2 → 70% streamer / 30% Twitch  (requires 350+ paid sub points
    ///                     for 3 consecutive months; capped at first $100,000/yr —
    ///                     reverts to L1 above that)
    ///
    /// Pass this into GetTwitchSubStreamerGain() to get the correct payout.
    /// </summary>
    public enum TwitchRevenueSplit
    {
        Standard,        // Default for all Affiliates and Partners
        PartnerPlusL1,   // 60/40 — Partner Plus level 1
        PartnerPlusL2    // 70/30 — Partner Plus level 2 (first $100k/yr only)
    }


    /// <summary>
    /// Twitch-specific helper methods.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   string pic      = lib.GetTwitchProfilePicture("osuphoenix");
    ///   string name     = lib.GetTwitchDisplayName("osuphoenix");
    ///   int    tier     = lib.GetTwitchSubTier();     // from current event args
    ///   string rewardId = lib.GetTwitchRewardId();    // from current event args
    /// </summary>
    public partial class OSWLib
    {
        /// <summary>
        /// Returns the broadcaster's user info (the channel owner).
        /// Used for operations that require the broadcaster's userId,
        /// such as fetching channel emotes from the Twitch API.
        /// Returns null if the call fails.
        /// </summary>
        public Streamer.bot.Plugin.Interface.Model.TwitchUserInfo GetTwitchBroadcaster()
        {
            try { return _CPH.TwitchGetBroadcaster(); }
            catch
            {
                LogWarn("GetTwitchBroadcaster failed.");
                return null;
            }
        }


        // ── Profile ───────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the profile image URL for a Twitch user by login name.
        /// Returns empty string if the user is not found.
        /// </summary>
        public string GetTwitchProfilePicture(string userName)
        {
            if (string.IsNullOrWhiteSpace(userName)) return string.Empty;
            try
            {
                TwitchUserInfoEx user = _CPH.TwitchGetExtendedUserInfoByLogin(userName);
                if (user == null) return string.Empty;
                return Utilities.ProfileHelper.StripSurrogates(user.ProfileImageUrl ?? string.Empty);
            }
            catch
            {
                LogWarn("GetTwitchProfilePicture failed for: " + userName);
                return string.Empty;
            }
        }

        /// <summary>
        /// Returns the profile image URL for a Twitch user by their user ID.
        /// Stores the result in the user's persisted var "targetUserPic" automatically.
        /// Returns empty string if the user is not found.
        /// </summary>
        public string GetTwitchProfilePictureById(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return string.Empty;
            try
            {
                TwitchUserInfoEx user = _CPH.TwitchGetExtendedUserInfoById(userId);
                if (user == null) return string.Empty;
                string url = Utilities.ProfileHelper.StripSurrogates(user.ProfileImageUrl ?? string.Empty);
                if (!string.IsNullOrWhiteSpace(url))
                    _CPH.SetTwitchUserVarById(userId, "targetUserPic", url, true);
                return url;
            }
            catch
            {
                LogWarn("GetTwitchProfilePictureById failed for ID: " + userId);
                return string.Empty;
            }
        }

        /// <summary>
        /// Returns the full extended user info for a Twitch user by login name.
        /// Returns null if the user is not found.
        /// </summary>
        public TwitchUserInfoEx GetTwitchUserInfo(string userName)
        {
            if (string.IsNullOrWhiteSpace(userName)) return null;
            try { return _CPH.TwitchGetExtendedUserInfoByLogin(userName); }
            catch
            {
                LogWarn("GetTwitchUserInfo failed for: " + userName);
                return null;
            }
        }

        /// <summary>
        /// Returns the full extended user info for a Twitch user by their user ID.
        /// Returns null if the user is not found.
        ///
        /// Prefer this over GetTwitchUserInfo() when you already have a userId —
        /// ID lookups are unambiguous and slightly faster than login lookups.
        /// </summary>
        public TwitchUserInfoEx GetTwitchUserInfoById(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId)) return null;
            try { return _CPH.TwitchGetExtendedUserInfoById(userId); }
            catch
            {
                LogWarn("GetTwitchUserInfoById failed for ID: " + userId);
                return null;
            }
        }

        /// <summary>
        /// Flexible extended user info lookup — accepts either a userId or a
        /// userLogin and returns a TwitchUserInfoEx with all available fields.
        ///
        /// ── Resolution order ─────────────────────────────────────────────────
        ///   1. userId supplied    → TwitchGetExtendedUserInfoById()   (preferred)
        ///   2. userLogin supplied → TwitchGetExtendedUserInfoByLogin() (fallback)
        ///   3. Neither supplied   → logs a warning and returns null
        ///
        /// Use this when the identifier you have depends on the trigger type —
        /// for example, Channel Points events supply userId, chat commands may
        /// only supply a login name.
        ///
        /// Returns null if the lookup fails or the user is not found.
        /// </summary>
        /// <param name="userId">Twitch numeric user ID (preferred if available).</param>
        /// <param name="userLogin">Twitch login name, lowercase (fallback).</param>
        public TwitchUserInfoEx GetExtendedUserInfo(string userId = null, string userLogin = null)
        {
            // Prefer ID — it's unambiguous and doesn't require a name→ID resolution step
            if (!string.IsNullOrWhiteSpace(userId))
            {
                try { return _CPH.TwitchGetExtendedUserInfoById(userId); }
                catch
                {
                    LogWarn("GetExtendedUserInfo (by ID) failed for: " + userId);
                    return null;
                }
            }

            // Fall back to login name if no ID was provided
            if (!string.IsNullOrWhiteSpace(userLogin))
            {
                try { return _CPH.TwitchGetExtendedUserInfoByLogin(userLogin); }
                catch
                {
                    LogWarn("GetExtendedUserInfo (by login) failed for: " + userLogin);
                    return null;
                }
            }

            // Neither was usable — log and bail cleanly
            LogWarn("GetExtendedUserInfo called with no userId or userLogin.");
            return null;
        }

        /// <summary>
        /// Returns the display name for a Twitch user by login name.
        /// Falls back to the login name itself if the API call fails.
        /// </summary>
        public string GetTwitchDisplayName(string userName)
        {
            if (string.IsNullOrWhiteSpace(userName)) return userName ?? string.Empty;
            try
            {
                TwitchUserInfoEx user = _CPH.TwitchGetExtendedUserInfoByLogin(userName);
                if (user != null && !string.IsNullOrWhiteSpace(user.UserName))
                    return user.UserName;
                return userName;
            }
            catch { return userName; }
        }


        // ── Subscription Tier ─────────────────────────────────────────────────

        /// <summary>
        /// Returns the subscription tier from the current event args as an integer.
        ///   Tier 1 → 1000  |  Tier 2 → 2000  |  Tier 3 → 3000  |  Prime → 1000
        /// Returns 0 if no tier information is present in args.
        /// </summary>
        public int GetTwitchSubTier()
        {
            try
            {
                string tier;
                if (!_CPH.TryGetArg("subTier", out tier) || string.IsNullOrWhiteSpace(tier))
                    return 0;
                switch (tier.ToLowerInvariant())
                {
                    case "tier1":
                    case "prime":  return 1000;
                    case "tier2":  return 2000;
                    case "tier3":  return 3000;
                    default:
                        int parsed;
                        return int.TryParse(tier, out parsed) ? parsed : 0;
                }
            }
            catch { return 0; }
        }

        /// <summary>
        /// Returns the subscription tier as a human-readable label.
        ///   1000 → "Tier 1"  |  2000 → "Tier 2"  |  3000 → "Tier 3"  |  Prime → "Prime"
        /// Returns "Unknown" if the tier cannot be determined.
        /// </summary>
        public string GetTwitchSubTierLabel()
        {
            try
            {
                string tier;
                if (!_CPH.TryGetArg("subTier", out tier) || string.IsNullOrWhiteSpace(tier))
                    return "Unknown";
                switch (tier.ToLowerInvariant())
                {
                    case "tier1":  return "Tier 1";
                    case "tier2":  return "Tier 2";
                    case "tier3":  return "Tier 3";
                    case "prime":  return "Prime";
                    default:       return tier;
                }
            }
            catch { return "Unknown"; }
        }

        // ── Subscription Value ────────────────────────────────────────────────

        /// <summary>
        /// Returns the viewer-facing price of the current subscription tier.
        ///   Tier 1 → $5.99  |  Tier 2 → $9.99  |  Tier 3 → $24.99
        ///   Returns 0 if the tier cannot be determined.
        ///
        /// Kept for backward compatibility — delegates to GetTwitchSubViewerCost()
        /// so the price table is only defined in one place.
        /// </summary>
        public double GetTwitchSubValue()
        {
            return GetTwitchSubViewerCost();
        }

        /// <summary>
        /// Returns the price the viewer pays for the current subscription tier.
        ///   Tier 1 → $5.99  |  Tier 2 → $9.99  |  Tier 3 → $24.99
        ///   Prime  → $0.00  (covered by Amazon Prime; viewer pays nothing extra)
        ///   Returns 0 if the tier cannot be determined.
        ///
        /// Use this when you want to display or log what the viewer spent.
        /// </summary>
        public double GetTwitchSubViewerCost()
        {
            switch (GetTwitchSubTier())
            {
                case 1000: return 5.99;   // Tier 1
                case 2000: return 9.99;   // Tier 2
                case 3000: return 24.99;  // Tier 3
                default:   return 0;
            }
        }

        /// <summary>
        /// Returns the estimated revenue the streamer earns from the current
        /// subscription tier, based on their revenue split level with Twitch.
        ///
        /// ── Split amounts by tier ────────────────────────────────────────────
        ///   Tier 1  ($5.99 viewer price):
        ///     Standard       → $3.00
        ///     PartnerPlusL1  → $2.99
        ///     PartnerPlusL2  → $3.49
        ///
        ///   Tier 2  ($9.99 viewer price):
        ///     Standard       → $5.00
        ///     PartnerPlusL1  → $5.99
        ///     PartnerPlusL2  → $6.99
        ///
        ///   Tier 3  ($24.99 viewer price):
        ///     Standard       → $12.50
        ///     PartnerPlusL1  → $14.99
        ///     PartnerPlusL2  → $17.49
        ///
        ///   Prime (any split) → $2.25 flat  (Twitch pays a fixed rate, no %)
        /// ────────────────────────────────────────────────────────────────────
        ///
        /// NOTE: These are pre-tax estimates. Twitch deducts taxes and payment
        /// processing fees before the split, so real payouts may be slightly
        /// lower depending on the viewer's region.
        /// </summary>
        /// <param name="split">
        ///   The revenue split tier. Defaults to Standard (50/50) if omitted.
        /// </param>
        /// <param name="isPrime">
        ///   True if this is a Prime Gaming subscription. Prime subs pay a flat
        ///   $2.25 regardless of split tier. Both Tier 1 and Prime share sub-tier
        ///   code 1000 in Streamer.bot, so this flag tells them apart.
        /// </param>
        public double GetTwitchSubStreamerGain(
            TwitchRevenueSplit split   = TwitchRevenueSplit.Standard,
            bool               isPrime = false)
        {
            // Prime Gaming subs bypass the split — flat payout always.
            if (isPrime) return 2.25;

            switch (GetTwitchSubTier())
            {
                case 1000: // Tier 1
                    switch (split)
                    {
                        case TwitchRevenueSplit.PartnerPlusL1: return 2.99;
                        case TwitchRevenueSplit.PartnerPlusL2: return 3.49;
                        default:                               return 3.00;
                    }

                case 2000: // Tier 2
                    switch (split)
                    {
                        case TwitchRevenueSplit.PartnerPlusL1: return 5.99;
                        case TwitchRevenueSplit.PartnerPlusL2: return 6.99;
                        default:                               return 5.00;
                    }

                case 3000: // Tier 3
                    switch (split)
                    {
                        case TwitchRevenueSplit.PartnerPlusL1: return 14.99;
                        case TwitchRevenueSplit.PartnerPlusL2: return 17.49;
                        default:                               return 12.50;
                    }

                default:
                    return 0;
            }
        }

        /// <summary>
        /// Returns the dollar value of a Bits cheer.
        /// Streamers receive 100% of Bits value at exactly $0.01 per Bit.
        /// Example: 1000 Bits → $10.00
        ///
        /// No split applies — Bits revenue goes entirely to the streamer.
        /// </summary>
        /// <param name="bits">The number of Bits cheered in the event.</param>
        public double GetTwitchBitsValue(int bits)
        {
            // Math.Round prevents floating-point drift (e.g. 999 * 0.01 = $9.9999...)
            return Math.Round(bits * 0.01, 2);
        }


        // ── Channel Points / Rewards ──────────────────────────────────────────

        /// <summary>
        /// Returns the reward ID from the current Channel Points redemption event.
        /// Returns empty string if not present in args.
        /// </summary>
        public string GetTwitchRewardId()
        {
            try
            {
                string id;
                _CPH.TryGetArg("rewardId", out id);
                return id ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>
        /// Returns the reward title from the current Channel Points redemption event.
        /// Returns empty string if not present in args.
        /// </summary>
        public string GetTwitchRewardTitle()
        {
            try
            {
                string title;
                _CPH.TryGetArg("rewardName", out title);
                return title ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>
        /// Returns the cost (in channel points) of the current redemption event.
        /// Returns 0 if not present in args.
        /// </summary>
        public int GetTwitchRewardCost()
        {
            try
            {
                int cost;
                _CPH.TryGetArg("rewardCost", out cost);
                return cost;
            }
            catch { return 0; }
        }

        /// <summary>
        /// Returns the user-supplied input text from the current Channel Points
        /// redemption (for rewards that require text input).
        /// Returns empty string if no input was provided.
        /// </summary>
        public string GetTwitchRewardInput()
        {
            try
            {
                string input;
                _CPH.TryGetArg("rawInput", out input);
                return input ?? string.Empty;
            }
            catch { return string.Empty; }
        }
    }
}

////YouTubeExtensions.cs//
/// namespace OSWTools
{
    /// <summary>
    /// YouTube-specific helper methods.
    ///
    /// IMPORTANT — YouTube profile pictures work differently from Twitch.
    /// YouTube does NOT have an API method like TwitchGetExtendedUserInfoByLogin.
    /// Instead, Streamer.bot exposes the profile image URL directly as event args:
    ///   "userProfileUrl"        — plain URL
    ///   "userProfileUrlEscaped" — URL-encoded version (fallback)
    ///
    /// These helpers read from the current event args, so they must be called
    /// inside an action triggered by a YouTube event.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   string pic    = lib.GetYouTubeProfilePicture();   // from current event args
    ///   string userId = lib.GetYouTubeUserId();
    /// </summary>
    public partial class OSWLib
    {
        // ── Profile ───────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the profile image URL for the current YouTube event's user.
        /// Reads from "userProfileUrl" arg (falls back to "userProfileUrlEscaped").
        /// Also stores the result in the user's persisted var "targetUserPic".
        /// Returns empty string if neither arg is present.
        /// </summary>
        public string GetYouTubeProfilePicture()
        {
            try
            {
                string userId;
                _CPH.TryGetArg("userId", out userId);

                string rawUrl;
                if (!_CPH.TryGetArg("userProfileUrl", out rawUrl) || string.IsNullOrWhiteSpace(rawUrl))
                    _CPH.TryGetArg("userProfileUrlEscaped", out rawUrl);

                if (string.IsNullOrWhiteSpace(rawUrl))
                {
                    // Try reading from the stored user var if available
                    if (!string.IsNullOrWhiteSpace(userId))
                        rawUrl = _CPH.GetYouTubeUserVarById<string>(userId, "targetUserPic", true) ?? string.Empty;
                }

                string safeUrl = Utilities.ProfileHelper.StripSurrogates(rawUrl ?? string.Empty);

                // Persist for future use
                if (!string.IsNullOrWhiteSpace(safeUrl) && !string.IsNullOrWhiteSpace(userId))
                    _CPH.SetYouTubeUserVarById(userId, "targetUserPic", safeUrl, true);

                return safeUrl;
            }
            catch
            {
                LogWarn("GetYouTubeProfilePicture failed.");
                return string.Empty;
            }
        }

        /// <summary>
        /// Returns the YouTube user/channel ID from the current event args.
        /// Returns empty string if not present.
        /// </summary>
        public string GetYouTubeUserId()
        {
            try
            {
                string userId;
                _CPH.TryGetArg("userId", out userId);
                return userId ?? string.Empty;
            }
            catch { return string.Empty; }
        }

        /// <summary>
        /// Returns the display name of the current YouTube event's user.
        /// Returns empty string if not present in args.
        /// </summary>
        public string GetYouTubeDisplayName()
        {
            try
            {
                string name;
                if (!_CPH.TryGetArg("userName", out name) || string.IsNullOrWhiteSpace(name))
                    _CPH.TryGetArg("user", out name);
                return name ?? string.Empty;
            }
            catch { return string.Empty; }
        }
    }
}

////////Theme Folder (OSWTheme.cs)////////
////OSWTheme.cs//
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace OSWTools.Theme
{
    // =========================================================================
    // OSWTheme — WinForms color palette, fonts, and paint helpers
    //
    // All values are System.Drawing types — the same ones you already use
    // when writing BackColor, ForeColor, Font, etc. on any WinForms control.
    //
    // USAGE in any script that references OSWTools.dll:
    //   using OSWTools.Theme;
    //
    //   pnl.BackColor  = OSWTheme.CBg;
    //   btn.BackColor  = OSWTheme.CAcc;
    //   btn.Font       = OSWTheme.FnB;
    //   pnlFooter.Paint += OSWTheme.PaintFooterGradient;
    // =========================================================================
    public static class OSWTheme
    {
        // ── Color helper ─────────────────────────────────────────────────
        // Converts a hex string like "#1A1A1A" into a System.Drawing.Color.
        // This is the same FC() you already use inside your scripts.
        public static Color FC(string hex) => ColorTranslator.FromHtml(hex);

        // ── Backgrounds ──────────────────────────────────────────────────
        /// <summary>Main window / form background.</summary>
        public static readonly Color CBg        = FC("#121212");

        /// <summary>Left panel, header, footer surface.</summary>
        public static readonly Color CPnl       = FC("#1C1C1C");

        /// <summary>Input controls, inner panel backgrounds.</summary>
        public static readonly Color CIn        = FC("#1E1E1E");

        /// <summary>Bottom of the window gradient (dark red).</summary>
        public static readonly Color CGradBottom = FC("#230000");

        // ── Borders & Dividers ────────────────────────────────────────────
        /// <summary>Divider lines, button borders, section separators.</summary>
        public static readonly Color CDiv       = FC("#464646");

        /// <summary>Lighter border — used on small control outlines.</summary>
        public static readonly Color CDivLight  = FC("#787878");

        // ── Accent — OSW Red ──────────────────────────────────────────────
        /// <summary>Primary action color — Save button, selected tab.</summary>
        public static readonly Color CAcc       = FC("#DC2828");

        /// <summary>Hover state for accent controls.</summary>
        public static readonly Color CAccHov    = FC("#E83535");

        /// <summary>Pressed / active state.</summary>
        public static readonly Color CAccPrs    = FC("#B41E1E");

        // ── Text ──────────────────────────────────────────────────────────
        /// <summary>Primary text — labels, control text.</summary>
        public static readonly Color CTxt       = Color.White;

        /// <summary>Secondary / muted text — hints, help labels, subtitles.</summary>
        public static readonly Color CDim       = FC("#888888");

        /// <summary>Link label color.</summary>
        public static readonly Color CLnk       = FC("#64C8FF");

        /// <summary>Plain-English preview text (amber).</summary>
        public static readonly Color CPrev      = FC("#FFC864");

        // ── State Colors ──────────────────────────────────────────────────
        public static readonly Color CSuccess   = FC("#4CAF50");
        public static readonly Color CWarning   = FC("#FFC107");
        public static readonly Color CError     = FC("#F44336");
        public static readonly Color CInfo      = FC("#2196F3");

        // ── Fonts ─────────────────────────────────────────────────────────
        // Defined once here instead of repeated in every script.

        /// <summary>Standard body font — Segoe UI 9pt.</summary>
        public static readonly Font Fn    = new Font("Segoe UI", 9f);

        /// <summary>Bold body font — Segoe UI 9pt Bold.</summary>
        public static readonly Font FnB   = new Font("Segoe UI", 9f, FontStyle.Bold);

        /// <summary>Small font — Segoe UI 8pt.</summary>
        public static readonly Font FnSm  = new Font("Segoe UI", 8f);

        /// <summary>Small italic — used for help text, hints.</summary>
        public static readonly Font FnH   = new Font("Segoe UI", 8f, FontStyle.Italic);

        /// <summary>Section header font — Segoe UI 9pt Bold.</summary>
        public static readonly Font FnSec = new Font("Segoe UI", 9f, FontStyle.Bold);

        /// <summary>Card title font — Segoe UI 9.5pt Bold.</summary>
        public static readonly Font FnCrd = new Font("Segoe UI", 9.5f, FontStyle.Bold);

        /// <summary>Small tag/pill font — Segoe UI 7pt Bold.</summary>
        public static readonly Font FnTag = new Font("Segoe UI", 7f, FontStyle.Bold);

        /// <summary>Large title font — Segoe UI 15pt Bold.</summary>
        public static readonly Font FnT   = new Font("Segoe UI", 15f, FontStyle.Bold);

        // ── Paint Helpers ─────────────────────────────────────────────────
        // These are Paint event handlers you wire up with +=
        // The DLL handles all the brush creation and cleanup internally.

        /// <summary>
        /// Paints the standard OSW footer gradient (dark -> dark red, top to bottom).
        /// Wire up with:  pnlFooter.Paint += OSWTheme.PaintFooterGradient;
        /// </summary>
        public static void PaintFooterGradient(object sender, PaintEventArgs e)
        {
            var pnl = (Panel)sender;
            using (var brush = new LinearGradientBrush(
                pnl.ClientRectangle,
                CPnl,           // top — blends with the panel above
                CGradBottom,    // bottom — dark red
                LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, pnl.ClientRectangle);
            }
            // FIX: Bug #3 — Wrapped Pen in using block.
            //      Previously: e.Graphics.DrawLine(new Pen(CDiv, 1), ...);
            //      The Pen was allocated but never disposed, leaking a GDI handle
            //      on every repaint. Paint events fire frequently (resize, focus,
            //      overlapping windows), so this would eventually exhaust the
            //      ~10,000 GDI handle limit and crash the process.
            using (var pen = new Pen(CDiv, 1))
            {
                e.Graphics.DrawLine(pen, 0, 0, pnl.Width, 0);
            }
        }

        /// <summary>
        /// Paints a simple dark panel background with a bottom-edge divider.
        /// Useful for header panels.
        /// Wire up with:  pnlHeader.Paint += OSWTheme.PaintHeaderBg;
        /// </summary>
        public static void PaintHeaderBg(object sender, PaintEventArgs e)
        {
            var pnl = (Panel)sender;
            // FIX: Bug #4 — Wrapped SolidBrush in using block (was leaking GDI handle).
            using (var brush = new SolidBrush(CPnl))
            {
                e.Graphics.FillRectangle(brush, pnl.ClientRectangle);
            }
            // FIX: Bug #5 — Wrapped Pen in using block (was leaking GDI handle).
            using (var pen = new Pen(CDiv, 1))
            {
                e.Graphics.DrawLine(pen, 0, pnl.Height - 1, pnl.Width, pnl.Height - 1);
            }
        }

        /// <summary>
        /// Paints a right-edge border on a panel (used on left-side list panels).
        /// Wire up with:  pnlLeft.Paint += OSWTheme.PaintRightBorder;
        /// </summary>
        public static void PaintRightBorder(object sender, PaintEventArgs e)
        {
            var pnl = (Panel)sender;
            // FIX: Bug #6 — Wrapped Pen in using block (was leaking GDI handle).
            using (var pen = new Pen(CDiv, 1))
            {
                e.Graphics.DrawLine(pen, pnl.Width - 1, 0, pnl.Width - 1, pnl.Height);
            }
        }

        // ── Logo ──────────────────────────────────────────────────────────

        /// <summary>StreamWorks logo URL used in OSW tool brand headers.</summary>
        public const string LogoUrl =
            "https://i0.wp.com/osuphoenix.tv/wp-content/uploads/2025/11/StreamWorks-500-px.webp?resize=150%2C150&ssl=1";
    }
}


////////Utilities Folder
////DpiHelper.cs//
/// using System;
using System.Runtime.InteropServices;

namespace OSWTools.Utilities
{
    /// <summary>
    /// Makes a WinForms window DPI-aware on the current monitor.
    ///
    /// Every OSW settings form that opens a window should call this first.
    /// It is safe to call multiple times — after the first successful call
    /// it becomes a no-op.
    ///
    /// USAGE (at the top of Execute() or ShowSettingsForm()):
    ///   DpiHelper.EnsureDpiAware();
    /// </summary>
    public static class DpiHelper
    {
        // Win32 P/Invoke declarations — these tell Windows how to scale
        // our window when the user has a non-100% display scale set.
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

        // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        // This is the best mode: the window scales independently per-monitor.
        private static readonly IntPtr PER_MON_V2 = new IntPtr(-4);

        // Flag so we only run the initialization once per process lifetime.
        private static bool _done = false;

        /// <summary>
        /// Call once before opening any WinForms window.
        /// Tries Per-Monitor V2 awareness first (Windows 10+),
        /// falls back to legacy SetProcessDPIAware on older systems.
        /// </summary>
        public static void EnsureDpiAware()
        {
            if (_done) return;

            try
            {
                // Per-Monitor V2 — best quality, crisp on all monitors
                if (SetThreadDpiAwarenessContext(PER_MON_V2) != IntPtr.Zero)
                {
                    _done = true;
                    return;
                }
            }
            catch { /* not available on older Windows — fall through */ }

            try
            {
                // Legacy fallback — still better than system DPI
                SetProcessDPIAware();
            }
            catch { /* ignore — best effort */ }

            _done = true;
        }
    }
}

////JsonHelper.cs//
/// using System;
using Newtonsoft.Json;

namespace OSWTools.Utilities
{
    /// <summary>
    /// Convenience wrappers around Newtonsoft.Json for common patterns
    /// found across OSW scripts.
    ///
    /// USAGE:
    ///   // Deep copy any serializable object
    ///   var copy = JsonHelper.Clone(original);
    ///
    ///   // Safe deserialize — returns fallback instead of throwing
    ///   var list = JsonHelper.SafeDeserialize<List<string>>(json, new List<string>());
    ///
    ///   // Compact serialize
    ///   string json = JsonHelper.Serialize(myObject);
    ///
    ///   // Pretty-print serialize
    ///   string pretty = JsonHelper.SerializePretty(myObject);
    /// </summary>
    public static class JsonHelper
    {
        /// <summary>
        /// Deep-copies an object by serializing then deserializing it.
        /// This is the safest way to clone a complex object graph in .NET 4.7.2.
        /// Returns null if the input is null.
        /// </summary>
        public static T Clone<T>(T obj)
        {
            if (obj == null) return default(T);
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(obj));
        }

        /// <summary>
        /// Deserializes JSON into <typeparamref name="T"/>.
        /// Returns <paramref name="fallback"/> if the JSON is null/empty or
        /// if deserialization throws — never propagates exceptions.
        /// </summary>
        public static T SafeDeserialize<T>(string json, T fallback = default(T))
        {
            if (string.IsNullOrWhiteSpace(json)) return fallback;
            try
            {
                var result = JsonConvert.DeserializeObject<T>(json);
                return result != null ? result : fallback;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Serializes an object to a compact (no whitespace) JSON string.
        /// Returns "null" if the object is null, never throws.
        /// </summary>
        public static string Serialize(object obj)
        {
            try
            {
                return JsonConvert.SerializeObject(obj, Formatting.None);
            }
            catch
            {
                return "null";
            }
        }

        /// <summary>
        /// Serializes an object to an indented (human-readable) JSON string.
        /// Useful for writing config files. Never throws.
        /// </summary>
        public static string SerializePretty(object obj)
        {
            try
            {
                return JsonConvert.SerializeObject(obj, Formatting.Indented);
            }
            catch
            {
                return "null";
            }
        }
    }
}

////OSWControls.cs//
/// using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using OSWTools.Theme;

namespace OSWTools.Utilities
{
    /// <summary>
    /// WinForms control factory methods for the OSW dark theme.
    ///
    /// These replace the MkBtn / MkLink / MkInput / MkCombo helpers that
    /// were previously copy-pasted into every script's settings form.
    ///
    /// USAGE:
    ///   using OSWTools.Utilities;
    ///
    ///   var btn  = OSWControls.MkBtn("Save", OSWTheme.CAcc);
    ///   var lnk  = OSWControls.MkLink("Discord", "https://discord.gg/TGPwXM7Kfv");
    ///   var txt  = OSWControls.MkInput();
    ///   var combo= OSWControls.MkCombo(new[]{"Option A","Option B"});
    ///   var chk  = OSWControls.MkCheck("Enable feature");
    /// </summary>
    public static class OSWControls
    {
        // ── Buttons ───────────────────────────────────────────────────────

        /// <summary>
        /// Creates a flat dark-themed button.
        /// </summary>
        public static Button MkBtn(string text, Color backColor)
        {
            var b = new Button
            {
                Text      = text,
                Font      = OSWTheme.Fn,
                ForeColor = OSWTheme.CTxt,
                BackColor = backColor,
                FlatStyle = FlatStyle.Flat,
                Height    = 26
            };
            b.FlatAppearance.BorderSize  = 1;
            b.FlatAppearance.BorderColor = OSWTheme.CDiv;
            return b;
        }

        /// <summary>
        /// Creates a flat dark-themed button at a specific position and size.
        /// Useful for absolute-positioned forms.
        /// </summary>
        public static Button MkBtn(string text, int x, int y, int width, int height)
        {
            var b = MkBtn(text, OSWTheme.CPnl);
            b.SetBounds(x, y, width, height);
            return b;
        }

        // ── Links ─────────────────────────────────────────────────────────

        /// <summary>
        /// Creates a LinkLabel that opens a URL in the default browser.
        /// Text and URL can be different strings.
        /// </summary>
        public static LinkLabel MkLink(string text, string url)
        {
            var l = new LinkLabel
            {
                Text      = text,
                Font      = OSWTheme.FnSm,
                BackColor = Color.Transparent,
                AutoSize  = true
            };
            l.LinkColor = OSWTheme.CLnk;
            l.LinkClicked += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                catch { /* best effort */ }
            };
            return l;
        }

        /// <summary>
        /// Adds the four standard OSW footer links (Website, Contact, Discord, Docs)
        /// to a FlowLayoutPanel.
        ///
        /// USAGE:
        ///   var links = new FlowLayoutPanel { ... };
        ///   OSWControls.AddOswFooterLinks(links, "https://your-docs-url");
        /// </summary>
        public static void AddOswFooterLinks(FlowLayoutPanel panel, string docsUrl)
        {
            panel.Controls.Add(MkLink("Explore Website",  "https://osuphoenix.tv/"));
            panel.Controls.Add(MkLink("More Imports",     "https://shop.osuphoenix.tv/pages/streamer-bot-widgets"));
            panel.Controls.Add(MkLink("Contact",          "mailto:OSUPhoenix.Gaming@gmail.com"));
            panel.Controls.Add(MkLink("Join Discord",     "https://discord.gg/TGPwXM7Kfv"));
            if (!string.IsNullOrWhiteSpace(docsUrl))
                panel.Controls.Add(MkLink("Instructions", docsUrl));
        }

        // ── Text inputs ───────────────────────────────────────────────────

        /// <summary>
        /// Creates a single-line dark-themed TextBox.
        /// </summary>
        public static TextBox MkInput()
        {
            return new TextBox
            {
                BackColor   = OSWTheme.CIn,
                ForeColor   = OSWTheme.CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font        = OSWTheme.Fn,
                Height      = 26
            };
        }

        /// <summary>
        /// Creates a multi-line dark-themed TextBox with a vertical scrollbar.
        /// </summary>
        public static TextBox MkMultilineInput(int height = 60)
        {
            return new TextBox
            {
                BackColor   = OSWTheme.CIn,
                ForeColor   = OSWTheme.CTxt,
                BorderStyle = BorderStyle.FixedSingle,
                Font        = OSWTheme.Fn,
                Height      = height,
                Multiline   = true,
                ScrollBars  = ScrollBars.Vertical
            };
        }

        // ── ComboBoxes ────────────────────────────────────────────────────

        /// <summary>
        /// Creates a flat dark-themed drop-down ComboBox pre-populated with items.
        /// Selects the first item automatically.
        /// </summary>
        public static ComboBox MkCombo(object[] items)
        {
            var c = new ComboBox
            {
                BackColor     = OSWTheme.CIn,
                ForeColor     = OSWTheme.CTxt,
                FlatStyle     = FlatStyle.Flat,
                Font          = OSWTheme.Fn,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Height        = 26
            };
            if (items != null) c.Items.AddRange(items);
            if (c.Items.Count > 0) c.SelectedIndex = 0;
            return c;
        }

        // ── CheckBoxes ────────────────────────────────────────────────────

        /// <summary>
        /// Creates a dark-themed CheckBox.
        /// </summary>
        public static CheckBox MkCheck(string text, bool isChecked = false)
        {
            return new CheckBox
            {
                Text      = text,
                Font      = OSWTheme.Fn,
                ForeColor = OSWTheme.CTxt,
                BackColor = Color.Transparent,
                Checked   = isChecked,
                Height    = 24,
                AutoSize  = false,
                Padding   = new Padding(2, 0, 0, 0)
            };
        }

        // ── Labels ────────────────────────────────────────────────────────

        /// <summary>
        /// Creates a cyan section-header label (e.g. "IDENTITY", "TRIGGER").
        /// </summary>
        public static Label MkSecHdr(string text)
        {
            return new Label
            {
                Text      = text,
                Font      = OSWTheme.FnSec,
                ForeColor = OSWTheme.CLnk,
                BackColor = Color.Transparent,
                AutoSize  = false,
                Height    = 22,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        /// <summary>
        /// Creates a 1px horizontal divider line.
        /// </summary>
        public static Label MkDivider()
        {
            return new Label
            {
                Height    = 1,
                BackColor = OSWTheme.CDiv,
                AutoSize  = false
            };
        }

        /// <summary>
        /// Creates a small muted field label (e.g. "OBS Scene Name").
        /// </summary>
        public static Label MkFieldLbl(string text)
        {
            return new Label
            {
                Text      = text,
                Font      = OSWTheme.FnSm,
                ForeColor = OSWTheme.CDim,
                BackColor = Color.Transparent,
                AutoSize  = false,
                Height    = 18
            };
        }

        // ── NumericUpDown ─────────────────────────────────────────────────

        /// <summary>
        /// Creates a dark-themed NumericUpDown spinner.
        /// </summary>
        public static NumericUpDown MkSpinner(decimal min, decimal max, decimal value, int decimalPlaces = 0)
        {
            return new NumericUpDown
            {
                Minimum       = min,
                Maximum       = max,
                Value         = Math.Max(min, Math.Min(max, value)),
                DecimalPlaces = decimalPlaces,
                BackColor     = OSWTheme.CIn,
                ForeColor     = OSWTheme.CTxt,
                Font          = OSWTheme.Fn,
                Height        = 26
            };
        }
    }
}

////ProfileHelper.cs//
/// using System;
using System.Linq;
using System.Text;

namespace OSWTools.Utilities
{
    // =========================================================================
    // ProfileHelper
    // Pure utility class — no CPH or Streamer.bot dependencies.
    // Provides username normalization and profile URL sanitization helpers
    // shared across all OSW tools via OSWTools.dll.
    //
    // Previously these methods were duplicated inside each Streamer.bot inline
    // script (Achievement System, Profile Snatcher, etc.). Moving them here
    // means a single fix benefits every tool that references the DLL.
    // =========================================================================
    public static class ProfileHelper
    {
        // Zero-width / invisible Unicode characters commonly injected into
        // chat usernames to create look-alike accounts or bypass string
        // comparisons. We strip these during handle normalization.
        private static readonly char[] ZeroWidth =
        {
            '\u200B', // ZERO WIDTH SPACE
            '\u200C', // ZERO WIDTH NON-JOINER
            '\u200D', // ZERO WIDTH JOINER
            '\uFEFF', // ZERO WIDTH NO-BREAK SPACE (byte-order mark)
            '\u200E', // LEFT-TO-RIGHT MARK
            '\u200F', // RIGHT-TO-LEFT MARK
            '\u2060', // WORD JOINER
        };

        // ─── StripSurrogates ─────────────────────────────────────────────────
        // Removes Unicode surrogate characters from a string.
        //
        // WHY: Profile image URLs returned by some platforms occasionally
        // contain lone surrogates (invalid in UTF-16). These cause crashes in
        // Newtonsoft.Json serialization and certain file I/O calls.
        // ─────────────────────────────────────────────────────────────────────
        public static string StripSurrogates(string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            return new string(input.Where(c => !char.IsSurrogate(c)).ToArray());
        }

        // ─── CleanHandle ─────────────────────────────────────────────────────
        // Normalizes a display name or login for consistent string comparison.
        //
        // Steps performed (in order):
        //   1. Trim leading / trailing whitespace
        //   2. Strip leading @ (e.g. "@osuphoenix" -> "osuphoenix")
        //   3. Remove control characters and zero-width Unicode chars
        //   4. Unicode NFKC normalization (collapses look-alike characters)
        //   5. Lowercase
        //
        // This matches the normalization applied by the exclusion-list checker
        // in the Achievement System, so lookups are reliable even when display
        // names arrive with decorative Unicode or formatting chars.
        // ─────────────────────────────────────────────────────────────────────
        public static string CleanHandle(string s)
        {
            if (string.IsNullOrWhiteSpace(s))
                return string.Empty;

            var trimmed = s.Trim().TrimStart('@');

            var filtered = new string(
                trimmed.Where(ch => !char.IsControl(ch) && !ZeroWidth.Contains(ch)).ToArray()
            );

            return filtered.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        }

        // ─── DetectPlatform ───────────────────────────────────────────────────
        // Identifies the streaming platform from Streamer.bot event arguments.
        // Returns "twitch", "youtube", or "kick" (always lowercase).
        //
        // Detection order:
        //   1. Explicit "platform" arg (override)
        //   2. "commandSource" arg (set by Command triggers)
        //   3. "userType" arg (set by some core triggers)
        //   4. Heuristic: YouTube exposes userProfileUrl;
        //                 Kick exposes targetUserProfileImageUrl
        //   5. Default fallback: "twitch"
        //
        // USAGE (from Streamer.bot inline code):
        //   string plat = ProfileHelper.DetectPlatform(
        //       name => args.ContainsKey(name) ? args[name]?.ToString() : null);
        // ─────────────────────────────────────────────────────────────────────
        public static string DetectPlatform(Func<string, string> getArg)
        {
            if (getArg == null)
                return "twitch";

            // 1) Explicit override
            string p = getArg("platform");
            if (!string.IsNullOrWhiteSpace(p))
                return p.ToLowerInvariant();

            // 2) Command source
            p = getArg("commandSource");
            if (!string.IsNullOrWhiteSpace(p))
                return p.ToLowerInvariant();

            // 3) User type
            p = getArg("userType");
            if (!string.IsNullOrWhiteSpace(p))
                return p.ToLowerInvariant();

            // 4) Heuristics
            if (!string.IsNullOrWhiteSpace(getArg("userProfileUrl")) ||
                !string.IsNullOrWhiteSpace(getArg("userProfileUrlEscaped")))
                return "youtube";

            if (!string.IsNullOrWhiteSpace(getArg("targetUserProfileImageUrl")) ||
                !string.IsNullOrWhiteSpace(getArg("targetUserProfileImageUrlEscaped")))
                return "kick";

            return "twitch";
        }
    }
}

////ReflectionHelper.cs//
/// using System;

namespace OSWTools.Utilities
{
    /// <summary>
    /// Safe property readers for Streamer.bot's anonymous/dynamic objects.
    ///
    /// WHY THIS EXISTS:
    /// Streamer.bot returns many objects (clips, users, channel info) as
    /// opaque types whose properties you can only access via reflection.
    /// Doing this inline every time is verbose and crashes if the property
    /// doesn't exist. These helpers wrap it in a safe try/catch.
    ///
    /// USAGE:
    ///   var clip = ...; // returned from CPH.GetClipsForUser(...)
    ///   string url  = ReflectionHelper.GetString(clip, "ThumbnailUrl");
    ///   bool mature = ReflectionHelper.GetBool(clip,   "IsMature", false);
    ///   double dur  = ReflectionHelper.GetDouble(clip, "Duration",  10.0);
    /// </summary>
    public static class ReflectionHelper
    {
        /// <summary>
        /// Reads a string property from an object by name.
        /// Returns <paramref name="fallback"/> if the property doesn't exist,
        /// is null, or throws.
        /// </summary>
        public static string GetString(object obj, string propertyName, string fallback = null)
        {
            try
            {
                var prop = obj?.GetType().GetProperty(propertyName);
                var value = prop?.GetValue(obj);
                return value?.ToString() ?? fallback;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Reads a bool property from an object by name.
        /// Returns <paramref name="fallback"/> if the property doesn't exist or throws.
        /// </summary>
        public static bool GetBool(object obj, string propertyName, bool fallback = false)
        {
            try
            {
                var prop = obj?.GetType().GetProperty(propertyName);
                var value = prop?.GetValue(obj);
                if (value == null) return fallback;
                if (value is bool b) return b;
                if (bool.TryParse(value.ToString(), out bool parsed)) return parsed;
                return fallback;
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Reads a double property from an object by name.
        /// Returns <paramref name="fallback"/> if the property doesn't exist or throws.
        /// </summary>
        public static double GetDouble(object obj, string propertyName, double fallback = 0.0)
        {
            try
            {
                var prop = obj?.GetType().GetProperty(propertyName);
                var value = prop?.GetValue(obj);
                if (value == null) return fallback;
                return Convert.ToDouble(value);
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Reads an int property from an object by name.
        /// Returns <paramref name="fallback"/> if the property doesn't exist or throws.
        /// </summary>
        public static int GetInt(object obj, string propertyName, int fallback = 0)
        {
            try
            {
                var prop = obj?.GetType().GetProperty(propertyName);
                var value = prop?.GetValue(obj);
                if (value == null) return fallback;
                return Convert.ToInt32(value);
            }
            catch
            {
                return fallback;
            }
        }

        /// <summary>
        /// Reads the first non-null, non-empty string from a list of candidate
        /// property names. Useful when SB returns objects with inconsistent
        /// property naming across API versions.
        ///
        /// USAGE:
        ///   string login = ReflectionHelper.GetFirstString(clip,
        ///       "BroadcasterLogin", "CreatorLogin", "Login");
        /// </summary>
        public static string GetFirstString(object obj, params string[] propertyNames)
        {
            foreach (var name in propertyNames)
            {
                var result = GetString(obj, name);
                if (!string.IsNullOrWhiteSpace(result))
                    return result;
            }
            return null;
        }
    }
}

////StaThread.cs//
/// using System;
using System.Threading;
using System.Windows.Forms;

namespace OSWTools.Utilities
{
    /// <summary>
    /// Launches a WinForms window on a dedicated STA thread.
    ///
    /// WHY THIS EXISTS:
    /// Streamer.bot executes C# scripts on MTA (multi-threaded apartment) threads.
    /// WinForms requires STA (single-threaded apartment) to function correctly.
    /// If you open a Form directly on an MTA thread you get clipboard errors,
    /// drag-and-drop failures, and unpredictable crashes.
    ///
    /// This helper creates a clean STA thread, runs your window on it,
    /// and blocks the calling thread until the window closes — so you can
    /// safely read DialogResult or output values afterward.
    ///
    /// USAGE:
    ///   StaThread.Run(() =>
    ///   {
    ///       Application.EnableVisualStyles();
    ///       using (var form = new MySettingsForm())
    ///       {
    ///           form.StartPosition = FormStartPosition.CenterScreen;
    ///           if (form.ShowDialog() == DialogResult.OK)
    ///           {
    ///               // read form results here — still on the STA thread
    ///           }
    ///       }
    ///   });
    ///   // execution continues here once the window is closed
    /// </summary>
    public static class StaThread
    {
        /// <summary>
        /// Runs <paramref name="action"/> on a dedicated STA thread and blocks
        /// until it completes. Any exception thrown inside is re-thrown on the
        /// calling thread.
        /// </summary>
        public static void Run(Action action)
        {
            if (action == null) throw new ArgumentNullException("action");

            Exception caught = null;

            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    caught = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;   // don't keep the process alive if SB exits
            thread.Start();
            thread.Join();                // block caller until window is closed

            // Re-throw on the calling thread so the script can log it via CPH
            if (caught != null)
                throw new Exception("StaThread caught an exception: " + caught.Message, caught);
        }
    }
}

////ColorUtils.cs//
using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace OSWTools.Utilities
{
    // =========================================================================
    //  ColorUtils  —  Color conversion helper for OSWTools
    //
    //  All methods are static — call them directly without instantiating:
    //      var rgba = ColorUtils.HexToRGBA("#FF6A00");
    //      long obs  = ColorUtils.RGBAToOBSColor(255, 106, 0, 180);
    //
    //  ── OBS COLOR FORMAT (ARGB) ──────────────────────────────────────────────
    //  OBS stores colors as a 32-bit integer in ARGB byte order:
    //      Bit 31–24 → Alpha   (most significant byte)
    //      Bit 23–16 → Red
    //      Bit  15–8 → Green
    //      Bit   7–0 → Blue    (least significant byte)
    //
    //  This matches what System.Drawing.Color.ToArgb() produces — confirmed by
    //  the StreamUP DLL which uses (long)(uint)color.ToArgb() to build OBS longs.
    //
    //  NOTE: An earlier version of this file incorrectly documented the format
    //  as ABGR (Alpha, Blue, Green, Red). It is actually ARGB. The test color
    //  0x6E000000 (black) masked the bug since R=0 and B=0 are identical when
    //  swapped. Any non-black color would have produced wrong results.
    //
    //  Example:
    //      OBS integer : 1845493760  →  0x6E000000
    //      OBS UI shows: #6e000000
    //      Decoded     : A=110 (43% opacity), R=0, G=0, B=0  →  black
    //
    //  ── WHY NO System.Drawing.Color? ─────────────────────────────────────────
    //  System.Drawing.Color is available in Streamer.bot and would simplify some
    //  of this code. We deliberately avoid it here to keep ColorUtils free of
    //  that dependency — making it easier to port or test outside of SB. The
    //  byte-shift arithmetic used below is equivalent to what Color.ToArgb() and
    //  Color.FromArgb() do internally.
    // =========================================================================

    public static class ColorUtils
    {
        // ── Hex ↔ RGBA ────────────────────────────────────────────────────────

        /// <summary>
        /// Converts a CSS-style hex color string to RGBA byte components.
        /// Accepts: #RGB, #RRGGBB, #RRGGBBAA, #AARRGGBB (with or without #).
        ///
        /// 8-character hex is treated as AARRGGBB — matching the OBS UI display
        /// format where alpha leads. This is the same interpretation used by
        /// OBS Studio's own color picker.
        ///
        /// Examples:
        ///   ColorUtils.HexToRGBA("#FF6A00")         → R=255, G=106, B=0,   A=255
        ///   ColorUtils.HexToRGBA("#806E000000")     → R=0,   G=0,   B=0,   A=128
        ///   ColorUtils.HexToRGBA("#F60")            → R=255, G=102, B=0,   A=255
        ///
        /// Returns (0, 0, 0, 0) if the string cannot be parsed.
        /// </summary>
        public static (byte R, byte G, byte B, byte A) HexToRGBA(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex))
                return (0, 0, 0, 0);

            hex = hex.TrimStart('#').Trim();

            try
            {
                switch (hex.Length)
                {
                    case 3: // #RGB → expand each nibble to a full byte
                        byte r3 = Convert.ToByte(new string(hex[0], 2), 16);
                        byte g3 = Convert.ToByte(new string(hex[1], 2), 16);
                        byte b3 = Convert.ToByte(new string(hex[2], 2), 16);
                        return (r3, g3, b3, 255);

                    case 6: // #RRGGBB — fully opaque
                        byte r6 = Convert.ToByte(hex.Substring(0, 2), 16);
                        byte g6 = Convert.ToByte(hex.Substring(2, 2), 16);
                        byte b6 = Convert.ToByte(hex.Substring(4, 2), 16);
                        return (r6, g6, b6, 255);

                    case 8: // #AARRGGBB — OBS UI format (alpha first)
                        byte a8 = Convert.ToByte(hex.Substring(0, 2), 16);
                        byte r8 = Convert.ToByte(hex.Substring(2, 2), 16);
                        byte g8 = Convert.ToByte(hex.Substring(4, 2), 16);
                        byte b8 = Convert.ToByte(hex.Substring(6, 2), 16);
                        return (r8, g8, b8, a8);

                    default:
                        return (0, 0, 0, 0);
                }
            }
            catch { return (0, 0, 0, 0); }
        }

        /// <summary>
        /// Converts RGBA byte components to a hex color string.
        /// Output: #RRGGBB when alpha is 255, or #AARRGGBB otherwise.
        ///
        /// Examples:
        ///   ColorUtils.RGBAToHex(255, 106, 0)       → "#FF6A00"
        ///   ColorUtils.RGBAToHex(255, 106, 0, 128)  → "#80FF6A00"
        /// </summary>
        public static string RGBAToHex(byte r, byte g, byte b, byte a = 255)
        {
            if (a == 255)
                return string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
            else
                return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", a, r, g, b);
        }


        // ── Universal String Parser ───────────────────────────────────────────

        /// <summary>
        /// Parses any common color string format into RGBA byte components.
        /// Accepts:
        ///   • Hex strings:        "#FF6A00", "#AARRGGBB", "#RGB"
        ///   • CSS rgb/rgba:       "rgb(255, 106, 0)", "rgba(255, 106, 0, 0.5)"
        ///   • CSS float alpha:    "rgba(255, 106, 0, 0.5)"  — alpha 0.0–1.0
        ///   • Integer alpha:      "rgba(255, 106, 0, 128)"  — alpha 0–255
        ///   • Named CSS colors:   "red", "cornflowerblue"
        ///   • Comma-separated:    "255, 106, 0" or "255, 106, 0, 128"
        ///
        /// Named color support uses a built-in lookup covering the most common
        /// CSS named colors (avoids requiring System.Drawing.ColorTranslator).
        ///
        /// Returns (0, 0, 0, 0) if the string cannot be parsed.
        /// </summary>
        public static (byte R, byte G, byte B, byte A) ParseColorString(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return (0, 0, 0, 0);

            string s = input.Trim();

            // ── Hex string ───────────────────────────────────────────────────
            if (s.StartsWith("#"))
                return HexToRGBA(s);

            // ── rgb() / rgba() ────────────────────────────────────────────────
            if (s.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
            {
                var matches = Regex.Matches(s, @"[\d.]+");
                if (matches.Count >= 3)
                {
                    byte r = ClampByte((int)double.Parse(matches[0].Value, CultureInfo.InvariantCulture));
                    byte g = ClampByte((int)double.Parse(matches[1].Value, CultureInfo.InvariantCulture));
                    byte b = ClampByte((int)double.Parse(matches[2].Value, CultureInfo.InvariantCulture));
                    byte a = 255;
                    if (matches.Count >= 4)
                    {
                        double rawA = double.Parse(matches[3].Value, CultureInfo.InvariantCulture);
                        // Float alpha (0.0–1.0) vs integer alpha (2–255) — detect by decimal point
                        a = rawA <= 1.0 && matches[3].Value.Contains(".")
                            ? (byte)Math.Round(rawA * 255.0)
                            : ClampByte((int)rawA);
                    }
                    return (r, g, b, a);
                }
                return (0, 0, 0, 0);
            }

            // ── Comma-separated R,G,B or R,G,B,A ────────────────────────────
            if (Regex.IsMatch(s, @"^\d"))
            {
                var parts = s.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3)
                {
                    byte r = ClampByte(int.Parse(parts[0], CultureInfo.InvariantCulture));
                    byte g = ClampByte(int.Parse(parts[1], CultureInfo.InvariantCulture));
                    byte b = ClampByte(int.Parse(parts[2], CultureInfo.InvariantCulture));
                    byte a = parts.Length >= 4
                        ? ClampByte(int.Parse(parts[3], CultureInfo.InvariantCulture))
                        : (byte)255;
                    return (r, g, b, a);
                }
            }

            // ── Named CSS colors (common subset) ─────────────────────────────
            switch (s.ToLowerInvariant())
            {
                case "black":       return (0,   0,   0,   255);
                case "white":       return (255, 255, 255, 255);
                case "red":         return (255, 0,   0,   255);
                case "lime":        return (0,   255, 0,   255);
                case "blue":        return (0,   0,   255, 255);
                case "yellow":      return (255, 255, 0,   255);
                case "cyan":
                case "aqua":        return (0,   255, 255, 255);
                case "magenta":
                case "fuchsia":     return (255, 0,   255, 255);
                case "orange":      return (255, 165, 0,   255);
                case "purple":      return (128, 0,   128, 255);
                case "green":       return (0,   128, 0,   255);
                case "pink":        return (255, 192, 203, 255);
                case "gray":
                case "grey":        return (128, 128, 128, 255);
                case "silver":      return (192, 192, 192, 255);
                case "maroon":      return (128, 0,   0,   255);
                case "navy":        return (0,   0,   128, 255);
                case "teal":        return (0,   128, 128, 255);
                case "olive":       return (128, 128, 0,   255);
                case "coral":       return (255, 127, 80,  255);
                case "salmon":      return (250, 128, 114, 255);
                case "gold":        return (255, 215, 0,   255);
                case "violet":      return (238, 130, 238, 255);
                case "indigo":      return (75,  0,   130, 255);
                case "transparent": return (0,   0,   0,   0);
                default:            return (0,   0,   0,   0);
            }
        }

        /// <summary>
        /// Parses any common color string format and returns an OBS color integer (ARGB).
        /// Combines ParseColorString and RGBAToOBSColor in one step.
        ///
        /// Returns 0 if the string cannot be parsed.
        /// </summary>
        public static long ParseToOBSColor(string input)
        {
            var (r, g, b, a) = ParseColorString(input);
            return RGBAToOBSColor(r, g, b, a);
        }


        // ── OBS Color (ARGB integer) ↔ RGBA ───────────────────────────────────

        /// <summary>
        /// Converts an OBS color integer (ARGB format) to RGBA byte components.
        ///
        /// OBS byte layout (matching System.Drawing.Color.ToArgb()):
        ///   Bits 31–24 → Alpha   (most significant)
        ///   Bits 23–16 → Red
        ///   Bits  15–8 → Green
        ///   Bits   7–0 → Blue    (least significant)
        ///
        /// Example:
        ///   ColorUtils.OBSColorToRGBA(1845493760)
        ///   → 0x6E000000 → A=110, R=0, G=0, B=0
        ///   → returns (R=0, G=0, B=0, A=110)   ← black at ~43% opacity
        /// </summary>
        public static (byte R, byte G, byte B, byte A) OBSColorToRGBA(long obsColor)
        {
            byte a = (byte)((obsColor >> 24) & 0xFF);
            byte r = (byte)((obsColor >> 16) & 0xFF); // ARGB: Red is in byte 2
            byte g = (byte)((obsColor >>  8) & 0xFF);
            byte b = (byte)((obsColor >>  0) & 0xFF); // ARGB: Blue is in byte 0
            return (r, g, b, a);
        }

        /// <summary>
        /// Converts RGBA byte components to an OBS color integer (ARGB format).
        ///
        /// Equivalent to (long)(uint)Color.FromArgb(a, r, g, b).ToArgb()
        /// which is exactly how StreamUP and OBS itself build these integers.
        ///
        /// Example:
        ///   ColorUtils.RGBAToOBSColor(0, 0, 0, 110)  → 1845493760  (0x6E000000)
        /// </summary>
        public static long RGBAToOBSColor(byte r, byte g, byte b, byte a = 255)
        {
            // ARGB: Alpha in high byte, Red next, Green, Blue in low byte
            return ((long)a << 24) | ((long)r << 16) | ((long)g << 8) | b;
        }

        /// <summary>
        /// Converts an OBS color integer to a hex string as displayed in OBS Studio.
        /// Output format: #AARRGGBB  (matches the OBS color picker display).
        ///
        /// Example:
        ///   ColorUtils.OBSColorToHex(1845493760)  → "#6E000000"
        /// </summary>
        public static string OBSColorToHex(long obsColor)
        {
            var (r, g, b, a) = OBSColorToRGBA(obsColor);
            return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", a, r, g, b);
        }

        /// <summary>
        /// Converts an OBS color integer to a standard CSS hex string.
        /// Output: #RRGGBB (alpha ignored) or #RRGGBBAA (alpha appended, CSS4).
        ///
        /// Note: CSS4 hex alpha (#RRGGBBAA) works in modern browsers but not all
        /// streaming overlay tools. Use OBSColorToCSSRgba() for the broadest
        /// compatibility when alpha matters.
        /// </summary>
        public static string OBSColorToCSSHex(long obsColor, bool includeAlpha = false)
        {
            var (r, g, b, a) = OBSColorToRGBA(obsColor);
            if (includeAlpha)
                return string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, a);
            else
                return string.Format("#{0:X2}{1:X2}{2:X2}", r, g, b);
        }

        /// <summary>
        /// Converts a hex string (OBS UI format #AARRGGBB or standard #RRGGBB)
        /// to an OBS color integer (ARGB format).
        ///
        /// Example:
        ///   ColorUtils.HexToOBSColor("#6E000000")  → 1845493760
        /// </summary>
        public static long HexToOBSColor(string hex)
        {
            var (r, g, b, a) = HexToRGBA(hex);
            return RGBAToOBSColor(r, g, b, a);
        }

        /// <summary>
        /// Returns the alpha component of an OBS color integer as a value
        /// between 0.0 (fully transparent) and 1.0 (fully opaque).
        ///
        /// Useful for setting opacity sliders or CSS rgba() alpha values.
        ///
        /// Example:
        ///   ColorUtils.OBSColorToAlphaFloat(1845493760)  → 0.431  (~43%)
        /// </summary>
        public static double OBSColorToAlphaFloat(long obsColor)
        {
            byte a = (byte)((obsColor >> 24) & 0xFF);
            return Math.Round(a / 255.0, 3);
        }


        // ── RGBA ↔ CSS rgba() String ──────────────────────────────────────────

        /// <summary>
        /// Converts RGBA byte components to a CSS rgba() string.
        /// Alpha is expressed as a float 0.0–1.0 as CSS expects.
        ///
        /// Example:
        ///   ColorUtils.RGBAToCSSRgba(255, 106, 0, 128)  → "rgba(255, 106, 0, 0.502)"
        /// </summary>
        public static string RGBAToCSSRgba(byte r, byte g, byte b, byte a = 255)
        {
            double alphaFloat = Math.Round(a / 255.0, 3);
            return string.Format("rgba({0}, {1}, {2}, {3})", r, g, b, alphaFloat);
        }

        /// <summary>
        /// Converts an OBS color integer directly to a CSS rgba() string.
        /// Convenient one-liner for injecting OBS colors into HTML overlays.
        ///
        /// Example:
        ///   ColorUtils.OBSColorToCSSRgba(1845493760)  → "rgba(0, 0, 0, 0.431)"
        /// </summary>
        public static string OBSColorToCSSRgba(long obsColor)
        {
            var (r, g, b, a) = OBSColorToRGBA(obsColor);
            return RGBAToCSSRgba(r, g, b, a);
        }


        // ── RGBA ↔ Normalized Floats (0.0–1.0) ───────────────────────────────

        /// <summary>
        /// Converts RGBA byte components (0–255) to normalized float components (0.0–1.0).
        /// Used by some graphics APIs and shader systems.
        ///
        /// Example:
        ///   ColorUtils.RGBAToFloat(255, 106, 0, 128)
        ///   → (R=1.0, G=0.416, B=0.0, A=0.502)
        /// </summary>
        public static (double R, double G, double B, double A) RGBAToFloat(byte r, byte g, byte b, byte a = 255)
        {
            return (
                Math.Round(r / 255.0, 3),
                Math.Round(g / 255.0, 3),
                Math.Round(b / 255.0, 3),
                Math.Round(a / 255.0, 3)
            );
        }

        /// <summary>
        /// Converts normalized float components (0.0–1.0) to RGBA byte components (0–255).
        /// Values are clamped to the valid range before conversion.
        /// </summary>
        public static (byte R, byte G, byte B, byte A) FloatToRGBA(double r, double g, double b, double a = 1.0)
        {
            // FIX: Bug #2 — Replaced Math.Clamp (not available in .NET Framework 4.8.1)
            //      with ClampDouble helper. Math.Clamp was added in .NET Core 2.0 only.
            return (
                (byte)(ClampDouble(r, 0.0, 1.0) * 255),
                (byte)(ClampDouble(g, 0.0, 1.0) * 255),
                (byte)(ClampDouble(b, 0.0, 1.0) * 255),
                (byte)(ClampDouble(a, 0.0, 1.0) * 255)
            );
        }


        // ── RGBA ↔ HSL ────────────────────────────────────────────────────────

        /// <summary>
        /// Converts RGBA byte components to HSL (Hue, Saturation, Lightness).
        ///   H → 0.0–360.0 degrees
        ///   S → 0.0–1.0
        ///   L → 0.0–1.0
        ///   A → 0.0–1.0 (passed through, converted from byte)
        ///
        /// HSL is useful for hue-shifting (recoloring UI elements) or checking
        /// whether a color is "light" or "dark" for contrast decisions.
        /// </summary>
        public static (double H, double S, double L, double A) RGBAToHSL(byte r, byte g, byte b, byte a = 255)
        {
            double rf = r / 255.0;
            double gf = g / 255.0;
            double bf = b / 255.0;

            double max   = Math.Max(rf, Math.Max(gf, bf));
            double min   = Math.Min(rf, Math.Min(gf, bf));
            double delta = max - min;

            double l = (max + min) / 2.0;
            double s = 0.0;
            double h = 0.0;

            if (delta > 0.00001)
            {
                s = l < 0.5
                    ? delta / (max + min)
                    : delta / (2.0 - max - min);

                if (max == rf)
                    h = ((gf - bf) / delta) % 6.0;
                else if (max == gf)
                    h = (bf - rf) / delta + 2.0;
                else
                    h = (rf - gf) / delta + 4.0;

                h *= 60.0;
                if (h < 0) h += 360.0;
            }

            return (Math.Round(h, 2), Math.Round(s, 3), Math.Round(l, 3), Math.Round(a / 255.0, 3));
        }

        /// <summary>
        /// Converts HSL values back to RGBA byte components.
        ///   H → 0.0–360.0 degrees
        ///   S → 0.0–1.0
        ///   L → 0.0–1.0
        ///   A → 0.0–1.0
        /// </summary>
        public static (byte R, byte G, byte B, byte A) HSLToRGBA(double h, double s, double l, double a = 1.0)
        {
            double r, g, b;

            if (s < 0.00001)
            {
                r = g = b = l; // achromatic (grey)
            }
            else
            {
                double q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
                double p = 2.0 * l - q;
                r = HueToChannel(p, q, h / 360.0 + 1.0 / 3.0);
                g = HueToChannel(p, q, h / 360.0);
                b = HueToChannel(p, q, h / 360.0 - 1.0 / 3.0);
            }

            return (
                (byte)Math.Round(r * 255),
                (byte)Math.Round(g * 255),
                (byte)Math.Round(b * 255),
                // FIX: Bug #2 — Replaced Math.Clamp with ClampDouble
                (byte)Math.Round(ClampDouble(a, 0.0, 1.0) * 255)
            );
        }

        // Internal helper for HSL → RGB channel conversion
        private static double HueToChannel(double p, double q, double t)
        {
            if (t < 0) t += 1.0;
            if (t > 1) t -= 1.0;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 1.0 / 2.0) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }


        // ── RGBA ↔ HSV ────────────────────────────────────────────────────────

        /// <summary>
        /// Converts RGBA byte components to HSV (Hue, Saturation, Value).
        ///   H → 0.0–360.0 degrees
        ///   S → 0.0–1.0
        ///   V → 0.0–1.0  (Value = brightness)
        ///   A → 0.0–1.0  (passed through unchanged)
        ///
        /// HSV maps more naturally to perceived brightness than HSL's Lightness,
        /// which is why color pickers tend to use it.
        /// </summary>
        public static (double H, double S, double V, double A) RGBAToHSV(byte r, byte g, byte b, byte a = 255)
        {
            double rf = r / 255.0;
            double gf = g / 255.0;
            double bf = b / 255.0;

            double max   = Math.Max(rf, Math.Max(gf, bf));
            double min   = Math.Min(rf, Math.Min(gf, bf));
            double delta = max - min;

            double v = max;
            double s = max < 0.00001 ? 0.0 : delta / max;
            double h = 0.0;

            if (delta > 0.00001)
            {
                if (max == rf)
                    h = ((gf - bf) / delta) % 6.0;
                else if (max == gf)
                    h = (bf - rf) / delta + 2.0;
                else
                    h = (rf - gf) / delta + 4.0;

                h *= 60.0;
                if (h < 0) h += 360.0;
            }

            return (Math.Round(h, 2), Math.Round(s, 3), Math.Round(v, 3), Math.Round(a / 255.0, 3));
        }

        /// <summary>
        /// Converts HSV values back to RGBA byte components.
        ///   H → 0.0–360.0 degrees
        ///   S → 0.0–1.0
        ///   V → 0.0–1.0
        ///   A → 0.0–1.0
        /// </summary>
        public static (byte R, byte G, byte B, byte A) HSVToRGBA(double h, double s, double v, double a = 1.0)
        {
            double r, g, b;

            if (s < 0.00001)
            {
                r = g = b = v; // achromatic
            }
            else
            {
                h = h % 360.0;
                if (h < 0) h += 360.0;
                double sector = h / 60.0;
                int    i      = (int)Math.Floor(sector);
                double f      = sector - i;
                double p      = v * (1.0 - s);
                double q      = v * (1.0 - s * f);
                double t_val  = v * (1.0 - s * (1.0 - f));

                switch (i % 6)
                {
                    case 0: r = v;     g = t_val; b = p;     break;
                    case 1: r = q;     g = v;     b = p;     break;
                    case 2: r = p;     g = v;     b = t_val; break;
                    case 3: r = p;     g = q;     b = v;     break;
                    case 4: r = t_val; g = p;     b = v;     break;
                    default: r = v;    g = p;     b = q;     break;
                }
            }

            return (
                (byte)Math.Round(r * 255),
                (byte)Math.Round(g * 255),
                (byte)Math.Round(b * 255),
                // FIX: Bug #2 — Replaced Math.Clamp with ClampDouble
                (byte)Math.Round(ClampDouble(a, 0.0, 1.0) * 255)
            );
        }


        // ── Luminance & Contrast ──────────────────────────────────────────────

        /// <summary>
        /// Returns the relative luminance of an RGB color (0.0–1.0).
        /// Uses the WCAG 2.1 formula for perceptual brightness.
        /// </summary>
        public static double GetLuminance(byte r, byte g, byte b)
        {
            double Linearize(byte c)
            {
                double v = c / 255.0;
                return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linearize(r) + 0.7152 * Linearize(g) + 0.0722 * Linearize(b);
        }

        /// <summary>
        /// Returns the best foreground color (black or white hex string) for text
        /// displayed on top of a given background color.
        /// </summary>
        public static string GetContrastColor(byte r, byte g, byte b)
        {
            return GetLuminance(r, g, b) > 0.179 ? "#000000" : "#FFFFFF";
        }

        /// <summary>
        /// Returns the best foreground hex color for text on an OBS color background.
        /// </summary>
        public static string GetContrastColorFromOBS(long obsColor)
        {
            var (r, g, b, _) = OBSColorToRGBA(obsColor);
            return GetContrastColor(r, g, b);
        }

        /// <summary>
        /// Returns the best foreground OBS color integer (black or white) for text
        /// displayed on top of an OBS color background.
        /// </summary>
        public static long GetContrastOBSColorFromOBS(long obsColor)
        {
            var (r, g, b, _) = OBSColorToRGBA(obsColor);
            return GetLuminance(r, g, b) > 0.179
                ? 4278190080L   // opaque black
                : 4294967295L;  // opaque white
        }


        // ── Random Color ──────────────────────────────────────────────────────

        /// <summary>
        /// Returns a random fully-opaque RGBA color.
        /// </summary>
        public static (byte R, byte G, byte B, byte A) GetRandomColor()
        {
            var rng = new Random();
            return ((byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256), 255);
        }

        /// <summary>
        /// Returns a random color as a #RRGGBB hex string.
        /// </summary>
        public static string GetRandomColorHex()
        {
            var (r, g, b, _) = GetRandomColor();
            return RGBAToHex(r, g, b);
        }

        /// <summary>
        /// Returns a random color as an OBS color integer (fully opaque).
        /// </summary>
        public static long GetRandomOBSColor()
        {
            var (r, g, b, a) = GetRandomColor();
            return RGBAToOBSColor(r, g, b, a);
        }


        // ── Color Lerp (Interpolation) ────────────────────────────────────────

        /// <summary>
        /// Linearly interpolates between two RGBA colors.
        /// t = 0.0 → fully colorA,  t = 1.0 → fully colorB.
        ///
        /// Example:
        ///   ColorUtils.LerpRGBA((255,0,0,255), (0,255,0,255), 0.5)
        ///   → (127, 127, 0, 255)
        /// </summary>
        public static (byte R, byte G, byte B, byte A) LerpRGBA(
            (byte R, byte G, byte B, byte A) colorA,
            (byte R, byte G, byte B, byte A) colorB,
            double t)
        {
            // FIX: Bug #2 — Replaced Math.Clamp with ClampDouble
            t = ClampDouble(t, 0.0, 1.0);
            return (
                (byte)Math.Round(colorA.R + (colorB.R - colorA.R) * t),
                (byte)Math.Round(colorA.G + (colorB.G - colorA.G) * t),
                (byte)Math.Round(colorA.B + (colorB.B - colorA.B) * t),
                (byte)Math.Round(colorA.A + (colorB.A - colorA.A) * t)
            );
        }

        /// <summary>
        /// Linearly interpolates between two OBS color integers.
        /// Returns the result as an OBS color integer (ARGB format).
        ///
        /// t = 0.0 → fully obsColorA,  t = 1.0 → fully obsColorB.
        /// </summary>
        public static long LerpOBSColor(long obsColorA, long obsColorB, double t)
        {
            var ca     = OBSColorToRGBA(obsColorA);
            var cb     = OBSColorToRGBA(obsColorB);
            var lerped = LerpRGBA(ca, cb, t);
            return RGBAToOBSColor(lerped.R, lerped.G, lerped.B, lerped.A);
        }


        // ── Alpha Adjustment ──────────────────────────────────────────────────

        /// <summary>
        /// Returns a new OBS color integer with the alpha channel replaced.
        /// </summary>
        public static long SetOBSColorAlpha(long obsColor, byte newAlpha)
        {
            var (r, g, b, _) = OBSColorToRGBA(obsColor);
            return RGBAToOBSColor(r, g, b, newAlpha);
        }

        /// <summary>
        /// Returns a new OBS color integer with alpha set from a float (0.0–1.0).
        /// </summary>
        public static long SetOBSColorAlphaFloat(long obsColor, double alpha)
        {
            // FIX: Bug #2 — Replaced Math.Clamp with ClampDouble
            byte a = (byte)(ClampDouble(alpha, 0.0, 1.0) * 255);
            return SetOBSColorAlpha(obsColor, a);
        }


        // ── Internal Helpers ──────────────────────────────────────────────────

        private static byte ClampByte(int value)
        {
            if (value < 0)   return 0;
            if (value > 255) return 255;
            return (byte)value;
        }

        // FIX: Bug #2 — Added ClampDouble helper to replace Math.Clamp.
        //      Math.Clamp was introduced in .NET Core 2.0 and does NOT exist
        //      in .NET Framework 4.8.1 (the target for this project/Streamer.bot).
        //      This helper uses Math.Max + Math.Min which are available in all
        //      .NET Framework versions. Produces identical results to Math.Clamp.
        private static double ClampDouble(double value, double min, double max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}

// =============================================================================
//  QUICK REFERENCE
// =============================================================================
//
//  HEX / RGBA
//    HexToRGBA("#FF6A00")                → (R=255, G=106, B=0, A=255)
//    HexToRGBA("#6E000000")              → (R=0,   G=0,   B=0, A=110)  ← OBS format
//    RGBAToHex(255, 106, 0)              → "#FF6A00"
//    RGBAToHex(255, 106, 0, 128)         → "#80FF6A00"
//
//  UNIVERSAL PARSER
//    ParseColorString("#FF6A00")          → (R=255, G=106, B=0,  A=255)
//    ParseColorString("rgb(255,106,0)")   → (R=255, G=106, B=0,  A=255)
//    ParseColorString("rgba(0,0,0,0.5)") → (R=0,   G=0,   B=0,  A=128)
//    ParseColorString("red")              → (R=255, G=0,   B=0,  A=255)
//    ParseColorString("255,106,0")        → (R=255, G=106, B=0,  A=255)
//    ParseToOBSColor("rgb(255,106,0)")    → OBS ARGB long directly
//
//  OBS ↔ RGBA  (ARGB format — confirmed by StreamUP Color.ToArgb() usage)
//    OBSColorToRGBA(1845493760)          → (R=0, G=0, B=0, A=110)
//    RGBAToOBSColor(0, 0, 0, 110)        → 1845493760
//
//  OBS ↔ HEX
//    OBSColorToHex(1845493760)           → "#6E000000"   (OBS UI format #AARRGGBB)
//    OBSColorToCSSHex(1845493760)        → "#000000"     (CSS, no alpha)
//    OBSColorToCSSHex(1845493760, true)  → "#0000006E"   (CSS4 with alpha appended)
//    HexToOBSColor("#6E000000")          → 1845493760
//
//  OBS → CSS
//    OBSColorToCSSRgba(1845493760)       → "rgba(0, 0, 0, 0.431)"
//    OBSColorToAlphaFloat(1845493760)    → 0.431
//
//  FLOAT COMPONENTS
//    RGBAToFloat(255, 128, 0, 255)       → (R=1.0, G=0.502, B=0.0, A=1.0)
//    FloatToRGBA(1.0, 0.502, 0.0)        → (R=255, G=128, B=0, A=255)
//
//  HSL
//    RGBAToHSL(255, 106, 0)             → (H=24.94, S=1.0, L=0.5, A=1.0)
//    HSLToRGBA(24.94, 1.0, 0.5)         → (R=255, G=106, B=0, A=255)
//
//  HSV
//    RGBAToHSV(255, 106, 0)             → (H=24.94, S=1.0, V=1.0, A=1.0)
//    HSVToRGBA(24.94, 1.0, 1.0)         → (R=255, G=106, B=0, A=255)
//
//  LUMINANCE / CONTRAST
//    GetLuminance(255, 106, 0)               → 0.351
//    GetContrastColor(255, 106, 0)           → "#000000"
//    GetContrastColorFromOBS(1845493760)     → "#FFFFFF"
//    GetContrastOBSColorFromOBS(1845493760)  → 4294967295  (white OBS int)
//
//  RANDOM
//    GetRandomColor()                    → random (R, G, B, 255) tuple
//    GetRandomColorHex()                 → random "#RRGGBB" string
//    GetRandomOBSColor()                 → random OBS ARGB long
//
//  LERP
//    LerpRGBA((255,0,0,255), (0,255,0,255), 0.5)  → (127, 127, 0, 255)
//    LerpOBSColor(obsRed, obsGreen, 0.5)           → OBS int at midpoint
//
//  ALPHA
//    SetOBSColorAlpha(1845493760, 255)       → 4278190080  (fully opaque black)
//    SetOBSColorAlphaFloat(1845493760, 0.5)  → 50% opacity black OBS int
//
// =============================================================================

////OSWLogger.cs//
/// // ============================================================================
//  OSWLogger.cs  —  OSWTools.dll
//  Dual-channel logger for all OSUPhoenix StreamWorks tools.
//
//  PURPOSE:
//    Logs to TWO destinations simultaneously:
//      1. Streamer.bot's built-in log  — visible to ALL developers using SB,
//                                        so they can see OSW activity and spot
//                                        conflicts with their own code.
//      2. OSW log file (C:\OSW\Logs\) — your private detailed diagnostics with
//                                        full timestamps, source tags, exception
//                                        traces, and session separators.
//
//  SETUP (call once in your OnInit / startup action):
//    OSWLogger.Init(CPH);
//    OSWLogger.PurgeOldLogs();
//
//  USAGE (from any C# Execute Code action or DLL method):
//    OSWLogger.Info("SAS",      "Achievement unlocked: GIF Gladiator");
//    OSWLogger.Warn("VendMenu", "Item had no price set, defaulting to 0");
//    OSWLogger.Error("GIFBattle","Prediction failed", ex);
//    OSWLogger.Debug("Felix",   "OpenAI response received: " + reply);
//
//  WHAT OTHER DEVELOPERS SEE IN STREAMER.BOT'S LOG:
//    SB's native log methods are called directly — no custom formatting.
//    The message you pass is exactly what shows up, just like any other SB code.
//    SB handles the timestamp and level label on their end automatically.
//
//  WHAT YOU SEE IN YOUR OSW LOG FILE:
//    [2026-03-29 14:32:01.443] [INFO ] [SAS         ] Achievement unlocked: GIF Gladiator
//    [2026-03-29 14:32:01.891] [ERROR] [GIFBattle   ] Prediction failed
//    [2026-03-29 14:32:01.892] [ERROR] [GIFBattle   ]   >> HttpException: 403 Forbidden
//
//  LOG FILE LOCATION:
//    C:\OSW\Logs\OSW_2026-03-29.log   (one file per day, purged after 30 days)
//
//  ADD TO PROJECT:
//    Place this file in your OSWTools project alongside OSWData.cs, etc.
//    No extra NuGet packages needed — uses System.IO only.
// ============================================================================

using System;
using System.IO;
using System.Text;
using Streamer.bot.Plugin.Interface;  // Required for IInlineInvokeProxy (CPH)

namespace OSWTools
{
    // ── Log Level Enum ────────────────────────────────────────────────────────
    // Ordered lowest → highest severity.
    // SetMinimumLevel() filters out anything below your chosen level.
    // Example: SetMinimumLevel(LogLevel.INFO) silences DEBUG lines in production.
    public enum LogLevel
    {
        VERBOSE = 0,  // Extremely fine detail — step-by-step tracing, loop iterations, etc.
        DEBUG   = 1,  // Diagnostic info — variable values, branches taken, state snapshots
        INFO    = 2,  // Normal operational events — action fired, item redeemed, etc.
        WARN    = 3,  // Unexpected but recoverable — missing config, fallback used, etc.
        ERROR   = 4   // Something broke and needs attention
    }


    // ── OSWLogger ─────────────────────────────────────────────────────────────
    // Static class — no instantiation needed. Call OSWLogger.Info(...) directly.
    public static class OSWLogger
    {
        // ── Streamer.bot CPH Reference ────────────────────────────────────────
        // Stored once via Init(CPH) and used to forward messages to SB's log.
        // Marked volatile so all threads always see the latest value.
        private static volatile IInlineInvokeProxy _cph = null;


        // ── Settings ─────────────────────────────────────────────────────────

        // Root folder where all OSW log files are saved.
        // Change this if your OSW folder lives somewhere else.
        private static readonly string LogFolder = @"C:\OSW\Logs";

        // Only messages at this level or above will be written to EITHER log.
        // Default is DEBUG — change to INFO for production to reduce noise,
        // or VERBOSE when you need every last detail during a tricky debug session.
        private static LogLevel _minimumLevel = LogLevel.DEBUG;

        // Logs older than this many days are deleted by PurgeOldLogs().
        // 30 days gives you a solid month of history to look back on.
        private static int _maxLogAgeDays = 30;


        // ── Thread Safety ─────────────────────────────────────────────────────
        // Streamer.bot can fire multiple actions at the same millisecond.
        // This lock object ensures only one thread writes to the file at a time,
        // preventing garbled or lost lines.
        private static readonly object _writeLock = new object();


        // ── Session Tracking ─────────────────────────────────────────────────
        // Tracks whether we've written the session header yet in this SB session.
        // Because this is a static field, it resets to false every time
        // Streamer.bot restarts and reloads the DLL.
        private static bool _sessionStarted = false;


        // ── Computed Log File Path ────────────────────────────────────────────
        // Generates today's log file name dynamically.
        // Each new calendar day automatically gets its own file.
        private static string LogFilePath =>
            Path.Combine(LogFolder, $"OSW_{DateTime.Now:yyyy-MM-dd}.log");


        // =====================================================================
        //  PUBLIC API  —  The methods you'll call from your tools
        // =====================================================================

        /// <summary>
        /// CALL THIS FIRST in your OnInit / startup action.
        /// Hands the logger a reference to CPH so it can forward messages to
        /// Streamer.bot's built-in log alongside the OSW file log.
        ///
        /// Example (in your startup C# Execute Code action):
        ///   OSWLogger.Init(CPH);
        ///   OSWLogger.PurgeOldLogs();
        ///   OSWLogger.Info("OSW", "Streamer.bot loaded — OSW tools ready");
        /// </summary>
        public static void Init(IInlineInvokeProxy cph)
        {
            _cph = cph;
        }

        /// <summary>
        /// Extremely fine detail — step-by-step tracing, loop values, raw API responses.
        /// Maps to CPH.LogVerbose() in Streamer.bot.
        /// Example: OSWLogger.Verbose("GIFBattle", "Checking entry: " + userName);
        /// </summary>
        public static void Verbose(string source, string message)
            => Write(LogLevel.VERBOSE, source, message);

        /// <summary>
        /// Fine-grained diagnostic info. Use while building/debugging.
        /// Maps to CPH.LogDebug() in Streamer.bot.
        /// Example: OSWLogger.Debug("GIFBattle", "Prediction ID = " + id);
        /// </summary>
        public static void Debug(string source, string message)
            => Write(LogLevel.DEBUG, source, message);

        /// <summary>
        /// Normal operational events. Use for the things you always want to see.
        /// Maps to CPH.LogInfo() in Streamer.bot.
        /// Example: OSWLogger.Info("SAS", "Achievement unlocked: GIF Gladiator");
        /// </summary>
        public static void Info(string source, string message)
            => Write(LogLevel.INFO, source, message);

        /// <summary>
        /// Something unexpected but the tool kept going.
        /// Maps to CPH.LogWarn() in Streamer.bot.
        /// Example: OSWLogger.Warn("VendMenu", "Price missing, defaulting to 0");
        /// </summary>
        public static void Warn(string source, string message)
            => Write(LogLevel.WARN, source, message);

        /// <summary>
        /// Something broke. Optionally pass the Exception for a full stack trace.
        /// Maps to CPH.LogError() in Streamer.bot.
        /// The exception detail (stack trace, inner exception) goes to the OSW
        /// file only — no need to flood SB's log with traces other devs don't need.
        /// Example: OSWLogger.Error("Felix", "OpenAI call failed", ex);
        /// </summary>
        public static void Error(string source, string message, Exception ex = null)
        {
            // The main error message goes to both channels via Write()
            Write(LogLevel.ERROR, source, message);

            // Exception detail goes to the OSW file only (via AppendLine directly)
            // so SB's log stays readable for other developers.
            if (ex != null)
            {
                string prefix = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [ERROR] [{source,-12}] ";
                AppendLine(prefix + $"  >> {ex.GetType().Name}: {ex.Message}");
                if (!string.IsNullOrEmpty(ex.StackTrace))
                    AppendLine(prefix + $"  >> Stack: {ex.StackTrace.Trim()}");

                // Also log inner exceptions if present (common with async/await failures)
                if (ex.InnerException != null)
                    AppendLine(prefix + $"  >> Inner: {ex.InnerException.Message}");
            }
        }

        /// <summary>
        /// Writes a blank separator line with an optional label.
        /// Useful for grouping related log lines together visually.
        /// Example: OSWLogger.Section("GIF Battle Round 2");
        /// </summary>
        public static void Section(string label = "")
        {
            // Build a divider that optionally includes the label in the middle
            string divider = string.IsNullOrEmpty(label)
                ? new string('─', 60)
                : $"── {label} " + new string('─', Math.Max(0, 55 - label.Length));

            // Write raw (no level/source prefix) so it reads cleanly in the file
            WriteRaw(divider);
        }

        /// <summary>
        /// Change the minimum log level at runtime.
        /// OSWLogger.SetMinimumLevel(LogLevel.INFO) to suppress DEBUG lines.
        /// OSWLogger.SetMinimumLevel(LogLevel.DEBUG) to see everything.
        /// </summary>
        public static void SetMinimumLevel(LogLevel level)
            => _minimumLevel = level;

        /// <summary>
        /// Deletes log files older than _maxLogAgeDays.
        /// Call this once at Streamer.bot startup (e.g. from your OnInit action).
        /// OSWLogger.PurgeOldLogs();
        /// </summary>
        public static void PurgeOldLogs()
        {
            try
            {
                if (!Directory.Exists(LogFolder)) return;

                DateTime cutoff = DateTime.Now.AddDays(-_maxLogAgeDays);

                foreach (string file in Directory.GetFiles(LogFolder, "OSW_*.log"))
                {
                    // Check the file's last write time against our cutoff
                    if (File.GetLastWriteTime(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
            }
            catch
            {
                // Silent fail — log cleanup should never crash a tool
            }
        }


        // =====================================================================
        //  PRIVATE INTERNALS  —  The actual write logic
        // =====================================================================

        /// <summary>
        /// Core write method. Sends to BOTH Streamer.bot's log and the OSW file.
        /// </summary>
        private static void Write(LogLevel level, string source, string message)
        {
            // Filter by minimum level first — no point doing any work below threshold
            if (level < _minimumLevel) return;

            // ── Channel 1: Streamer.bot's built-in log ────────────────────────
            // Uses SB's native CPH methods exactly as SB expects — no custom
            // formatting or prefixing. The message is passed through as-is,
            // the same way any other developer's code would call these methods.
            // SB handles the timestamp and level label on their side.
            if (_cph != null)
            {
                try
                {
                    switch (level)
                    {
                        case LogLevel.VERBOSE: _cph.LogVerbose(message); break;
                        case LogLevel.DEBUG:   _cph.LogDebug(message);   break;
                        case LogLevel.INFO:    _cph.LogInfo(message);    break;
                        case LogLevel.WARN:    _cph.LogWarn(message);    break;
                        case LogLevel.ERROR:   _cph.LogError(message);   break;
                    }
                }
                catch
                {
                    // Silent fail — if SB's log method throws for any reason,
                    // we still want the OSW file log to succeed below.
                }
            }

            // ── Channel 2: OSW log file ───────────────────────────────────────
            // Full detail with timestamp, level, and source column.
            // This is where verbosity lives — timestamps, source tags, exception
            // traces, session headers. Everything SB's log can't give you.
            //
            // Format:  [2026-03-29 14:32:01.443] [INFO   ] [SAS         ] Message here
            // {level,-7}   left-pads level name to 7 chars (VERBOSE is the longest).
            // {source,-12} left-pads source to 12 chars — adjust if your tool
            //              names run longer than that.
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] " +
                          $"[{level,-7}] " +
                          $"[{source,-12}] " +
                          message;

            AppendLine(line);
        }

        /// <summary>
        /// Writes a raw line with no formatting prefix (used by Section()).
        /// </summary>
        private static void WriteRaw(string line)
            => AppendLine($"                                      {line}");
        //                  ↑ padding to align with the message column above

        /// <summary>
        /// Handles the actual file I/O. All writes go through here.
        /// The lock ensures thread safety — only one write at a time.
        /// </summary>
        private static void AppendLine(string line)
        {
            // lock(_writeLock) means: "if another thread is already in here,
            // wait until it's done before I enter." This prevents two threads
            // from writing simultaneously and scrambling the file.
            lock (_writeLock)
            {
                try
                {
                    // Make sure the log folder exists (creates it if not)
                    Directory.CreateDirectory(LogFolder);

                    // First write of this session? Add a visible session header.
                    // This makes it easy to see where each SB restart begins
                    // when you're reading through the log.
                    if (!_sessionStarted)
                    {
                        _sessionStarted = true;
                        string header =
                            Environment.NewLine +
                            "╔══════════════════════════════════════════════════════════╗" + Environment.NewLine +
                            $"║  OSW Session Started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}                    ║" + Environment.NewLine +
                            "╚══════════════════════════════════════════════════════════╝";

                        File.AppendAllText(LogFilePath, header + Environment.NewLine, Encoding.UTF8);
                    }

                    // Append the formatted line to today's log file
                    File.AppendAllText(LogFilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                    // Silent fail — logging should NEVER crash a tool.
                    // If the log file is locked or the path is bad,
                    // the tool keeps running, it just misses that line.
                }
            }
        }
    }
}

////UrlHelper.cs//
/// // ═══════════════════════════════════════════════════════════════════
//  OSWTools — Utilities/UrlHelper.cs                    DLL v1.1.0
//
//  Static helpers for URL validation and domain allowlist checking.
//
//  WHY THIS IS IN THE DLL:
//    Multiple OSW tools need to validate user-submitted URLs — the
//    GIF Display, any future clip/image submission features, link
//    approval queues, etc. Centralising this avoids duplicated logic
//    and subtle differences between implementations.
//
//  PLACEMENT:
//    Utilities/ → static class, no CPH dependency, safe anywhere.
//    No csproj change needed — the existing wildcard glob picks it up.
//
//  USAGE:
//    using OSWTools.Utilities;
//
//    bool ok  = UrlHelper.IsValidUrl("https://tenor.com/abc");
//    bool ok2 = UrlHelper.IsAllowedDomain(url, cfg.AllowedDomains);
//    string h = UrlHelper.GetHost("https://media.tenor.com/abc");  // "media.tenor.com"
// ═══════════════════════════════════════════════════════════════════

using System;
using System.Collections.Generic;

namespace OSWTools.Utilities
{
    /// <summary>
    /// Static helpers for URL validation and domain allowlist checking.
    /// No Streamer.bot / CPH dependency — safe to use anywhere.
    /// </summary>
    public static class UrlHelper
    {
        // ── IsValidUrl ────────────────────────────────────────────────
        /// <summary>
        /// Returns true if <paramref name="url"/> is a well-formed
        /// absolute HTTP or HTTPS URL.
        /// Returns false for null, empty, or non-HTTP schemes (ftp:, etc.).
        /// Never throws.
        /// </summary>
        /// <example>
        ///   UrlHelper.IsValidUrl("https://tenor.com/abc")  → true
        ///   UrlHelper.IsValidUrl("not a url")              → false
        ///   UrlHelper.IsValidUrl("ftp://files.example.com")→ false
        /// </example>
        public static bool IsValidUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;

            // Uri.TryCreate handles the heavy lifting of RFC-compliant parsing.
            // We then restrict to http/https only — we never want ftp://, file://,
            // javascript:, data:, etc. coming through from chat.
            Uri uri;
            return Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri)
                && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        // ── GetHost ───────────────────────────────────────────────────
        /// <summary>
        /// Returns the host portion of a URL, lowercased and with any
        /// leading "www." stripped.
        /// Returns <see cref="string.Empty"/> if the URL is invalid.
        /// Never throws.
        /// </summary>
        /// <example>
        ///   GetHost("https://www.Tenor.com/path")    → "tenor.com"
        ///   GetHost("https://media.tenor.com/path")  → "media.tenor.com"
        ///   GetHost("not a url")                     → ""
        /// </example>
        public static string GetHost(string url)
        {
            if (!IsValidUrl(url)) return string.Empty;

            string host = new Uri(url).Host.ToLowerInvariant();

            // Strip www. so callers can normalise domains simply
            if (host.StartsWith("www.")) host = host.Substring(4);

            return host;
        }

        // ── IsAllowedDomain ───────────────────────────────────────────
        /// <summary>
        /// Returns true if the URL's host is within one of the entries in
        /// <paramref name="allowedDomains"/>.
        ///
        /// Matching rules:
        ///   • Case-insensitive
        ///   • "www." is stripped from both sides before comparison
        ///   • Exact match:    "tenor.com"       matches "https://tenor.com/…"
        ///   • Subdomain match: "tenor.com"      matches "https://media.tenor.com/…"
        ///   • An empty/null collection returns <c>true</c> (no restriction).
        ///
        /// Never throws.
        /// </summary>
        /// <example>
        ///   var allowed = new List&lt;string&gt; { "tenor.com", "giphy.com" };
        ///
        ///   IsAllowedDomain("https://tenor.com/abc",       allowed) → true
        ///   IsAllowedDomain("https://media.tenor.com/abc", allowed) → true  (subdomain)
        ///   IsAllowedDomain("https://evil.com/tenor.com",  allowed) → false (path, not host)
        ///   IsAllowedDomain("https://i.giphy.com/abc",     allowed) → true  (subdomain)
        ///   IsAllowedDomain("https://imgur.com/abc",       allowed) → false
        /// </example>
        public static bool IsAllowedDomain(string url, IEnumerable<string> allowedDomains)
        {
            // Null or empty collection = no restriction applied
            if (allowedDomains == null) return true;

            string host = GetHost(url);
            if (string.IsNullOrEmpty(host)) return false;   // invalid URL

            foreach (string domain in allowedDomains)
            {
                if (string.IsNullOrWhiteSpace(domain)) continue;

                // Normalise the allowlist entry the same way we normalise the URL host
                string d = domain.Trim().ToLowerInvariant();
                if (d.StartsWith("www.")) d = d.Substring(4);

                // Exact match:    host == "tenor.com"
                // Subdomain match: host ends with ".tenor.com"
                //   This handles "media.tenor.com", "c.tenor.com", etc.
                //   The leading dot prevents "badtenor.com" from matching "tenor.com".
                if (host == d || host.EndsWith("." + d)) return true;
            }

            return false;
        }
    }
}

////ObsBuilder.cs//
using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OSWTools
{
    /// <summary>
    /// OSWObsBuilder — OBS auto-provisioning helpers.
    /// Part of OSWTools\Utilities\OSWObsBuilder.cs
    ///
    /// All methods follow an "EnsureXxxExists" pattern:
    ///   - Check whether the thing already exists in OBS
    ///   - Create it only if missing
    ///   - Return true if it exists or was created successfully
    ///   - Return false and log the reason if something went wrong
    ///
    /// Every method is safe to call on every tool startup —
    /// it will never duplicate something that's already in OBS.
    ///
    /// USAGE:
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///   lib.EnsureSceneExists("My Scene");
    ///   lib.EnsureSourceExists("My Scene", "My Source", "image_source", "{\"file\":\"C:\\\\img.png\"}");
    ///   lib.EnsureMoveSourceFilterExists("My Scene", "Fly In", "Camera", 0, 0, 1.0, 1.0, 100, 100, 0, 2000);
    ///   int id = lib.GetSceneItemId("My Scene", "Camera");
    /// </summary>
    public partial class OSWLib
    {
        // ─────────────────────────────────────────────
        // SCENES
        // ─────────────────────────────────────────────

        /// <summary>
        /// Checks whether a scene exists in OBS and creates it if not.
        /// Returns true if the scene exists or was created successfully.
        /// </summary>
        /// <param name="sceneName">The exact OBS scene name to check or create.</param>
        /// <param name="obsConnection">OBS connection index. Defaults to 0.</param>
        public bool EnsureSceneExists(string sceneName, int obsConnection = 0)
        {
            try
            {
                if (ObsSceneExists(sceneName, obsConnection))
                    return true;

                _CPH.ObsSendRaw("CreateScene", $"{{\"sceneName\":\"{sceneName}\"}}", obsConnection);
                LogInfo($"[ObsBuilder] Created scene: '{sceneName}'");
                return true;
            }
            catch (Exception ex)
            {
                LogError($"[ObsBuilder] EnsureSceneExists failed for '{sceneName}': {ex.Message}");
                return false;
            }
        }

        // ─────────────────────────────────────────────
        // SOURCES / INPUTS
        // ─────────────────────────────────────────────

        /// <summary>
        /// Checks whether a source exists in a scene and creates it if not.
        ///
        /// inputKind examples:
        ///   "ffmpeg_source"         — video / GIF / WebM
        ///   "image_source"          — still image
        ///   "browser_source"        — browser / HTML overlay
        ///   "wasapi_output_capture" — desktop audio capture
        ///   "wasapi_input_capture"  — microphone capture
        ///
        /// inputSettingsJson is the raw OBS JSON settings string for that source type.
        /// Examples:
        ///   ffmpeg_source:  "{\"local_file\":\"C:\\\\file.webm\",\"looping\":true,\"is_local_file\":true}"
        ///   image_source:   "{\"file\":\"C:\\\\image.png\"}"
        ///   browser_source: "{\"url\":\"http://localhost:8080\",\"width\":1920,\"height\":1080}"
        ///
        /// Returns true if the source exists or was created successfully.
        /// </summary>
        /// <param name="sceneName">The scene to add the source to.</param>
        /// <param name="sourceName">The exact name for the source.</param>
        /// <param name="inputKind">The OBS input kind identifier string.</param>
        /// <param name="inputSettingsJson">Raw OBS JSON settings for this input kind.</param>
        /// <param name="obsConnection">OBS connection index. Defaults to 0.</param>
        public bool EnsureSourceExists(
            string sceneName,
            string sourceName,
            string inputKind,
            string inputSettingsJson,
            int obsConnection = 0)
        {
            try
            {
                if (ObsSourceExistsInScene(sceneName, sourceName, obsConnection))
                    return true;

                // CreateInput both registers the input globally and adds it to the scene
                string createJson = $"{{" +
                    $"\"sceneName\":\"{sceneName}\"," +
                    $"\"inputName\":\"{sourceName}\"," +
                    $"\"inputKind\":\"{inputKind}\"," +
                    $"\"inputSettings\":{inputSettingsJson}," +
                    $"\"sceneItemEnabled\":true" +
                    $"}}";

                _CPH.ObsSendRaw("CreateInput", createJson, obsConnection);
                LogInfo($"[ObsBuilder] Created source '{sourceName}' ({inputKind}) in scene '{sceneName}'");
                return true;
            }
            catch (Exception ex)
            {
                LogError($"[ObsBuilder] EnsureSourceExists failed for '{sourceName}' in '{sceneName}': {ex.Message}");
                return false;
            }
        }

        // ─────────────────────────────────────────────
        // FILTERS — GENERIC
        // ─────────────────────────────────────────────

        /// <summary>
        /// Checks whether a filter exists on a source and creates it if not.
        /// This is the generic version — works for any OBS filter type.
        ///
        /// filterKind examples:
        ///   "move_source_filter"      — Move Source Filter plugin
        ///   "color_correction_filter" — built-in color correction
        ///   "gpu_delay"               — built-in render delay
        ///   "chroma_key_filter"       — built-in chroma key
        ///
        /// filterSettingsJson is the raw OBS JSON settings for that filter type.
        /// Example for color correction: "{\"brightness\":0.5,\"contrast\":0.2}"
        ///
        /// Returns true if the filter exists or was created successfully.
        /// </summary>
        /// <param name="sourceName">The source (or scene) to add the filter to.</param>
        /// <param name="filterName">The display name for the filter in OBS.</param>
        /// <param name="filterKind">The OBS filter kind identifier string.</param>
        /// <param name="filterSettingsJson">Raw OBS JSON settings for this filter kind.</param>
        /// <param name="obsConnection">OBS connection index. Defaults to 0.</param>
        public bool EnsureFilterExists(
            string sourceName,
            string filterName,
            string filterKind,
            string filterSettingsJson,
            int obsConnection = 0)
        {
            try
            {
                if (ObsFilterExistsOnSource(sourceName, filterName, obsConnection))
                    return true;

                string createJson = $"{{" +
                    $"\"sourceName\":\"{sourceName}\"," +
                    $"\"filterName\":\"{filterName}\"," +
                    $"\"filterKind\":\"{filterKind}\"," +
                    $"\"filterSettings\":{filterSettingsJson}" +
                    $"}}";

                _CPH.ObsSendRaw("CreateSourceFilter", createJson, obsConnection);
                LogInfo($"[ObsBuilder] Created filter '{filterName}' ({filterKind}) on '{sourceName}'");
                return true;
            }
            catch (Exception ex)
            {
                LogError($"[ObsBuilder] EnsureFilterExists failed for '{filterName}' on '{sourceName}': {ex.Message}");
                return false;
            }
        }

        // ─────────────────────────────────────────────
        // FILTERS — MOVE SOURCE FILTER (typed convenience wrapper)
        // ─────────────────────────────────────────────

        /// <summary>
        /// Checks whether a Move Source Filter exists on a source and creates it if not.
        /// Typed convenience wrapper around EnsureFilterExists for the move_source_filter plugin.
        ///
        /// Parameters map directly to Move Source Filter settings:
        ///   targetSource  — the source the filter targets (pass empty string if unused)
        ///   posX / posY   — destination position in OBS canvas pixels
        ///   scaleX/scaleY — scale multiplier (1.0 = original size)
        ///   width/height  — bounds size
        ///   rotation      — rotation in degrees
        ///   duration      — animation duration in milliseconds
        ///
        /// Returns true if the filter exists or was created successfully.
        /// </summary>
        public bool EnsureMoveSourceFilterExists(
            string sourceName,
            string filterName,
            string targetSource,
            double posX,
            double posY,
            double scaleX,
            double scaleY,
            double width,
            double height,
            double rotation,
            int    duration,
            int    obsConnection = 0)
        {
            try
            {
                // Build settings as a typed anonymous object so JsonConvert
                // handles all the nesting and escaping — no hand-crafted JSON strings
                var settings = new
                {
                    source   = targetSource,
                    pos      = new { x = posX,   y = posY },
                    scale    = new { x = scaleX, y = scaleY },
                    bounds   = new { x = width,  y = height },
                    rot      = rotation,
                    duration = duration
                };

                string filterSettingsJson = JsonConvert.SerializeObject(settings);

                // Delegate to the generic method so all existence-check
                // and creation logic lives in exactly one place
                return EnsureFilterExists(
                    sourceName,
                    filterName,
                    "move_source_filter",
                    filterSettingsJson,
                    obsConnection);
            }
            catch (Exception ex)
            {
                LogError($"[ObsBuilder] EnsureMoveSourceFilterExists failed for '{filterName}' on '{sourceName}': {ex.Message}");
                return false;
            }
        }

        // ─────────────────────────────────────────────
        // SCENE ITEM LOOKUP
        // ─────────────────────────────────────────────

        /// <summary>
        /// Returns the sceneItemId for a named source in a scene.
        /// Searches recursively into nested scenes automatically.
        /// Returns -1 if the source is not found anywhere in the scene tree.
        ///
        /// Useful when you need to perform transform or visibility operations
        /// that require the sceneItemId rather than just the source name.
        /// </summary>
        /// <param name="sceneName">The top-level scene to search.</param>
        /// <param name="sourceName">The source name to find.</param>
        /// <param name="obsConnection">OBS connection index. Defaults to 0.</param>
        public int GetSceneItemId(string sceneName, string sourceName, int obsConnection = 0)
        {
            try
            {
                string responseJson = _CPH.ObsSendRaw(
                    "GetSceneItemList",
                    $"{{\"sceneName\":\"{sceneName}\"}}",
                    obsConnection);

                if (string.IsNullOrEmpty(responseJson))
                {
                    LogWarn($"[ObsBuilder] GetSceneItemList returned empty for scene '{sceneName}'");
                    return -1;
                }

                var response   = JsonConvert.DeserializeObject<JObject>(responseJson);
                var sceneItems = response["sceneItems"] as JArray;

                if (sceneItems == null)
                {
                    LogWarn($"[ObsBuilder] No sceneItems found in scene '{sceneName}'");
                    return -1;
                }

                foreach (var item in sceneItems)
                {
                    string itemName = item["sourceName"]?.ToString();

                    if (itemName == sourceName)
                        return Convert.ToInt32(item["sceneItemId"]);

                    // Recurse into any nested scenes automatically
                    if (item["sourceType"]?.ToString() == "scene")
                    {
                        int nestedId = GetSceneItemId(itemName, sourceName, obsConnection);
                        if (nestedId != -1)
                            return nestedId;
                    }
                }

                LogWarn($"[ObsBuilder] Source '{sourceName}' not found in scene '{sceneName}'");
                return -1;
            }
            catch (Exception ex)
            {
                LogError($"[ObsBuilder] GetSceneItemId failed for '{sourceName}' in '{sceneName}': {ex.Message}");
                return -1;
            }
        }

        // ─────────────────────────────────────────────
        // PRIVATE HELPERS
        // Pure checkers — no logging, used only by the Ensure methods above.
        // Prefixed with "Obs" to avoid name collisions with other partial files.
        // ─────────────────────────────────────────────

        private bool ObsSceneExists(string sceneName, int obsConnection)
        {
            string json     = _CPH.ObsSendRaw("GetSceneList", "{}", obsConnection);
            var    response = JsonConvert.DeserializeObject<JObject>(json);
            var    scenes   = response["scenes"] as JArray;

            if (scenes == null) return false;

            foreach (var scene in scenes)
            {
                if (scene["sceneName"]?.ToString() == sceneName)
                    return true;
            }

            return false;
        }

        private bool ObsSourceExistsInScene(string sceneName, string sourceName, int obsConnection)
        {
            string json     = _CPH.ObsSendRaw("GetSceneItemList", $"{{\"sceneName\":\"{sceneName}\"}}", obsConnection);
            var    response = JsonConvert.DeserializeObject<JObject>(json);
            var    items    = response["sceneItems"] as JArray;

            if (items == null) return false;

            foreach (var item in items)
            {
                if (item["sourceName"]?.ToString() == sourceName)
                    return true;
            }

            return false;
        }

        private bool ObsFilterExistsOnSource(string sourceName, string filterName, int obsConnection)
        {
            string json     = _CPH.ObsSendRaw("GetSourceFilterList", $"{{\"sourceName\":\"{sourceName}\"}}", obsConnection);
            var    response = JsonConvert.DeserializeObject<JObject>(json);
            var    filters  = response["filters"] as JArray;

            if (filters == null) return false;

            foreach (var filter in filters)
            {
                if (filter["filterName"]?.ToString() == filterName)
                    return true;
            }

            return false;
        }
    }
}
////ObsTargeting.cs//
using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OSWTools
{
    /// <summary>
    /// OSWObsTargeting — OBS canvas-space targeting and Move Source Filter alignment.
    /// Part of OSWTools\Utilities\OSWObsTargeting.cs
    ///
    /// Calculates where a mover source needs to be positioned so it lands
    /// centered on a target source, regardless of where the target sits on
    /// the OBS canvas or what alignment either source uses.
    ///
    /// Designed to work hand-in-hand with OSWObsBuilder — call EnsureMoveSourceFilterExists
    /// first to guarantee the filter exists, then AimMoveFilterAtSource to point it.
    ///
    /// TYPICAL USAGE (full setup in ~5 lines):
    ///
    ///   var lib = new OSWLib(CPH, "My Tool");
    ///
    ///   // One-time setup — safe to call every run
    ///   lib.EnsureSceneExists("[My Widget Scene]");
    ///   lib.EnsureSourceExists("[My Widget Scene]", "[V] MySprite", "ffmpeg_source", "{...}");
    ///   lib.EnsureMoveSourceFilterExists("[My Widget Scene]", "[V] MySprite", "To Target", "", 0, 0, 1, 1, 100, 100, 0, 2000);
    ///
    ///   // Point the filter at wherever the camera is right now
    ///   lib.AimMoveFilterAtSource("[My Widget Scene]", "[V] MySprite", "To Target", "Facecam");
    ///
    /// The method auto-detects the current active OBS scene so you don't need
    /// to pass it — it will find the target source even inside nested scenes.
    /// </summary>
    public partial class OSWLib
    {
        // ─────────────────────────────────────────────
        // PRIMARY PUBLIC METHOD
        // ─────────────────────────────────────────────

        /// <summary>
        /// Calculates the canvas-space center of targetSource and updates filterName
        /// on nestedScene so that moverSource will animate to land centered on it.
        ///
        /// Handles all OBS alignment combinations correctly for both the target
        /// and the mover, so position is accurate regardless of how either source
        /// is aligned in the scene.
        ///
        /// The current active OBS scene is detected automatically — you don't need
        /// to pass it. The target is searched recursively through nested scenes.
        /// </summary>
        /// <param name="nestedScene">
        ///   The scene that owns the mover source and the Move Source Filter.
        ///   e.g. "[OSUR&D Widget] Poke-Man's Ball"
        /// </param>
        /// <param name="moverSource">
        ///   The source that physically moves on screen.
        ///   e.g. "[V] Pokeball"
        /// </param>
        /// <param name="filterName">
        ///   The name of the Move Source Filter to update.
        ///   e.g. "To Target"
        /// </param>
        /// <param name="targetSource">
        ///   The source to aim at — typically a camera or image in the active scene.
        ///   e.g. "Facecam"
        /// </param>
        /// <param name="scaleAdjust">
        ///   Optional percentage to scale the mover up or down relative to its
        ///   current OBS scale. 0 = no change, 50 = 50% larger, -25 = 25% smaller.
        ///   Defaults to 0.
        /// </param>
        /// <param name="obsConnection">OBS connection index. Defaults to 0.</param>
        /// <returns>True if the filter was updated successfully, false otherwise.</returns>
        public bool AimMoveFilterAtSource(
            string nestedScene,
            string moverSource,
            string filterName,
            string targetSource,
            double scaleAdjust    = 0.0,
            int    obsConnection  = 0)
        {
            try
            {
                // Step 1 — find which scene is active right now
                string currentScene = _CPH.ObsGetCurrentScene();
                if (string.IsNullOrEmpty(currentScene))
                {
                    LogError("[Targeting] Could not determine the current OBS scene.");
                    return false;
                }

                // Step 2 — locate the target source anywhere in the scene tree
                int targetItemId = GetSceneItemId(currentScene, targetSource, obsConnection);
                if (targetItemId == -1)
                {
                    LogError($"[Targeting] Target source '{targetSource}' not found in scene '{currentScene}'.");
                    return false;
                }

                // Step 3 — read the target's full transform from OBS
                OBSTransform targetTransform = GetTransform(currentScene, targetItemId, obsConnection);
                if (targetTransform == null)
                {
                    LogError($"[Targeting] Could not read transform for '{targetSource}' in '{currentScene}'.");
                    return false;
                }

                // Step 4 — locate the mover source inside the nested scene
                int moverItemId = GetSceneItemId(nestedScene, moverSource, obsConnection);
                if (moverItemId == -1)
                {
                    LogError($"[Targeting] Mover source '{moverSource}' not found in scene '{nestedScene}'.");
                    return false;
                }

                // Step 5 — read the mover's full transform from OBS
                // This gives us real source dimensions (no hardcoding needed)
                OBSTransform moverTransform = GetTransform(nestedScene, moverItemId, obsConnection);
                if (moverTransform == null)
                {
                    LogError($"[Targeting] Could not read transform for '{moverSource}' in '{nestedScene}'.");
                    return false;
                }

                // Step 6 — calculate the canvas-space center of the target
                // OBS position (posX/posY) is the location of the alignment ANCHOR POINT,
                // not necessarily the top-left corner. We resolve the anchor using the
                // alignment bitfield so we always get the true center regardless of how
                // the target source is aligned in the scene.
                double targetCenterX = ResolveAnchorToCenter(
                    targetTransform.PosX,
                    targetTransform.Width,
                    isLeft:   (targetTransform.Alignment & 1) != 0,
                    isRight:  (targetTransform.Alignment & 2) != 0);

                double targetCenterY = ResolveAnchorToCenter(
                    targetTransform.PosY,
                    targetTransform.Height,
                    isLeft:   (targetTransform.Alignment & 4) != 0,   // top = bit 2
                    isRight:  (targetTransform.Alignment & 8) != 0);  // bottom = bit 3

                LogDebug($"[Targeting] Target '{targetSource}' canvas center: ({targetCenterX:F1}, {targetCenterY:F1})");

                // Step 7 — apply scale adjustment to the mover
                // scaleAdjust is a percentage on top of whatever scale OBS already has
                double adjustedScaleX = moverTransform.ScaleX * (1.0 + scaleAdjust / 100.0);
                double adjustedScaleY = moverTransform.ScaleY * (1.0 + scaleAdjust / 100.0);

                // Scaled pixel dimensions of the mover on the canvas
                double scaledMoverW = moverTransform.SourceWidth  * adjustedScaleX;
                double scaledMoverH = moverTransform.SourceHeight * adjustedScaleY;

                LogDebug($"[Targeting] Mover '{moverSource}' scaled size: ({scaledMoverW:F1} x {scaledMoverH:F1}), scale: ({adjustedScaleX:F3}, {adjustedScaleY:F3})");

                // Step 8 — calculate where to put the mover's ANCHOR POINT so its
                // visual center lands on the target's center.
                //
                // The top-left corner of the mover should be at:
                //   (targetCenterX - scaledMoverW/2, targetCenterY - scaledMoverH/2)
                //
                // Then we shift from top-left corner to the mover's own anchor point
                // using the same bitfield logic, so the filter position is correct
                // regardless of how the mover source is aligned.
                double moverAnchorOffsetX = ResolveTopLeftToAnchor(
                    scaledMoverW,
                    isLeft:   (moverTransform.Alignment & 1) != 0,
                    isRight:  (moverTransform.Alignment & 2) != 0);

                double moverAnchorOffsetY = ResolveTopLeftToAnchor(
                    scaledMoverH,
                    isLeft:   (moverTransform.Alignment & 4) != 0,
                    isRight:  (moverTransform.Alignment & 8) != 0);

                int finalPosX = (int)Math.Round((targetCenterX - scaledMoverW / 2.0) + moverAnchorOffsetX);
                int finalPosY = (int)Math.Round((targetCenterY - scaledMoverH / 2.0) + moverAnchorOffsetY);

                LogDebug($"[Targeting] Filter '{filterName}' final position: ({finalPosX}, {finalPosY})");

                // Step 9 — push the calculated values into the Move Source Filter
                var filterSettings = new
                {
                    pos   = new { x = finalPosX, y = finalPosY },
                    scale = new { x = Math.Round(adjustedScaleX, 3),
                                  y = Math.Round(adjustedScaleY, 3) },
                    bounds = new { x = (int)targetTransform.Width,
                                   y = (int)targetTransform.Height }
                };

                string filterSettingsJson = JsonConvert.SerializeObject(filterSettings);
                _CPH.ObsSendRaw(
                    "SetSourceFilterSettings",
                    $"{{\"sourceName\":\"{nestedScene}\"," +
                    $"\"filterName\":\"{filterName}\"," +
                    $"\"filterSettings\":{filterSettingsJson}}}",
                    obsConnection);

                LogInfo($"[Targeting] '{filterName}' aimed at '{targetSource}' → pos ({finalPosX}, {finalPosY}), scale ({adjustedScaleX:F3}, {adjustedScaleY:F3})");
                return true;
            }
            catch (Exception ex)
            {
                LogError($"[Targeting] AimMoveFilterAtSource failed: {ex.Message}");
                return false;
            }
        }

        // ─────────────────────────────────────────────
        // TRANSFORM HELPER
        // ─────────────────────────────────────────────

        /// <summary>
        /// Reads a scene item's full OBS transform and returns it as a typed object.
        /// Returns null if the call fails or the response is missing expected fields.
        /// </summary>
        private OBSTransform GetTransform(string sceneName, int sceneItemId, int obsConnection)
        {
            try
            {
                string json = _CPH.ObsSendRaw(
                    "GetSceneItemTransform",
                    $"{{\"sceneName\":\"{sceneName}\",\"sceneItemId\":{sceneItemId}}}",
                    obsConnection);

                if (string.IsNullOrEmpty(json))
                    return null;

                var root      = JsonConvert.DeserializeObject<JObject>(json);
                var transform = root?["sceneItemTransform"];

                if (transform == null)
                    return null;

                return new OBSTransform
                {
                    PosX         = transform["positionX"]?.Value<double>() ?? 0,
                    PosY         = transform["positionY"]?.Value<double>() ?? 0,
                    Width        = transform["width"]?.Value<double>()     ?? 0,
                    Height       = transform["height"]?.Value<double>()    ?? 0,
                    ScaleX       = transform["scaleX"]?.Value<double>()    ?? 1,
                    ScaleY       = transform["scaleY"]?.Value<double>()    ?? 1,
                    SourceWidth  = transform["sourceWidth"]?.Value<double>()  ?? 0,
                    SourceHeight = transform["sourceHeight"]?.Value<double>() ?? 0,
                    Alignment    = transform["alignment"]?.Value<int>()    ?? 0,
                    Rotation     = transform["rotation"]?.Value<double>()  ?? 0
                };
            }
            catch (Exception ex)
            {
                LogError($"[Targeting] GetTransform failed for item {sceneItemId} in '{sceneName}': {ex.Message}");
                return null;
            }
        }

        // ─────────────────────────────────────────────
        // ALIGNMENT MATH HELPERS
        // ─────────────────────────────────────────────

        /// <summary>
        /// Given an OBS anchor position along one axis, resolves it to the CENTER
        /// of the source along that axis.
        ///
        /// OBS alignment is a bitfield. For each axis, exactly one of three states applies:
        ///   isLeft=true  → anchor is at the leading edge  (left or top)
        ///   isRight=true → anchor is at the trailing edge (right or bottom)
        ///   both false   → anchor is at the center (OBS default)
        ///
        /// Works identically for X (left/right) and Y (top/bottom) — just pass
        /// the correct bits for the axis you're resolving.
        ///
        /// Example for X axis:
        ///   isLeft  = (alignment & 1) != 0   // bit 0 = left
        ///   isRight = (alignment & 2) != 0   // bit 1 = right
        ///
        /// Example for Y axis:
        ///   isLeft  = (alignment & 4) != 0   // bit 2 = top
        ///   isRight = (alignment & 8) != 0   // bit 3 = bottom
        /// </summary>
        private static double ResolveAnchorToCenter(double anchorPos, double size, bool isLeft, bool isRight)
        {
            // Resolve anchor to the leading edge (top-left corner equivalent)
            double leadingEdge;
            if      (isLeft)  leadingEdge = anchorPos;               // anchor IS the leading edge
            else if (isRight) leadingEdge = anchorPos - size;        // anchor is trailing, shift back
            else              leadingEdge = anchorPos - size / 2.0;  // anchor is center, shift back

            return leadingEdge + size / 2.0;
        }

        /// <summary>
        /// Given the desired TOP-LEFT corner position of a source, calculates where
        /// the anchor point should be placed, accounting for the source's alignment.
        ///
        /// This is the inverse of ResolveAnchorToCenter — used to convert our
        /// calculated "where the top-left should be" back into the anchor coordinate
        /// that OBS and Move Source Filter actually use for positioning.
        ///
        /// Returns the OFFSET from the top-left corner to the anchor point.
        /// Add this to your top-left position to get the anchor position.
        ///
        /// Uses the same isLeft/isRight convention as ResolveAnchorToCenter.
        /// </summary>
        private static double ResolveTopLeftToAnchor(double size, bool isLeft, bool isRight)
        {
            if      (isLeft)  return 0;           // anchor is already at the leading edge
            else if (isRight) return size;        // anchor is at the trailing edge
            else              return size / 2.0;  // anchor is at center
        }
    }

    // ─────────────────────────────────────────────
    // DATA TRANSFER OBJECT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Typed representation of the OBS GetSceneItemTransform response.
    /// Used internally by OSWObsTargeting — not exposed on the public API.
    ///
    /// Key distinction:
    ///   SourceWidth/SourceHeight — the NATIVE resolution of the media file or capture
    ///   Width/Height             — the RENDERED size on the OBS canvas after scaling
    ///   ScaleX/ScaleY            — the multiplier between source and rendered size
    ///
    /// For targeting math we use SourceWidth/SourceHeight × Scale for the mover
    /// (to get its true canvas footprint) and Width/Height for the target
    /// (OBS already gives us the rendered size directly).
    /// </summary>
    internal class OBSTransform
    {
        public double PosX         { get; set; }  // Canvas position of anchor point (X)
        public double PosY         { get; set; }  // Canvas position of anchor point (Y)
        public double Width        { get; set; }  // Rendered width on canvas
        public double Height       { get; set; }  // Rendered height on canvas
        public double ScaleX       { get; set; }  // Horizontal scale multiplier
        public double ScaleY       { get; set; }  // Vertical scale multiplier
        public double SourceWidth  { get; set; }  // Native source width (unscaled)
        public double SourceHeight { get; set; }  // Native source height (unscaled)
        public int    Alignment    { get; set; }  // OBS alignment bitfield
        public double Rotation     { get; set; }  // Rotation in degrees
    }
}



////////Versioning Folder
///OSWVersion.cs//
/// namespace OSWTools
{
    /// <summary>
    /// Single source of truth for the DLL version and GitHub release location.
    /// Bump Current before each build, then tag the release on GitHub.
    /// </summary>
    public static class OSWVersion
    {
        public const string Current     = "1.0.0";
        public const string GitHubOwner = "OSUPhoenix";
        public const string GitHubRepo  = "OSWTools";

        public static string GitHubApiLatest
        {
            get { return "https://api.github.com/repos/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest"; }
        }

        public static string GitHubDllDownload
        {
            get { return "https://github.com/" + GitHubOwner + "/" + GitHubRepo + "/releases/latest/download/OSWTools.dll"; }
        }
    }
}

////UpdateChecker.cs//
/// using System;
using System.IO;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace OSWTools.Versioning
{
    /// <summary>The result of an update check against GitHub.</summary>
    public class UpdateCheckResult
    {
        public bool   UpdateAvailable  { get; set; }
        public string InstalledVersion { get; set; }
        public string LatestVersion    { get; set; }
        public bool   CheckSucceeded   { get; set; }
        public string ErrorMessage     { get; set; }
        public bool   UpdateStaged     { get; set; }
        public string ReleaseNotes     { get; set; }
    }

    /// <summary>
    /// Handles the full update lifecycle for OSWTools.dll.
    ///
    /// Three-stage process:
    ///   1. CheckAsync()          - Hit GitHub API, compare versions.
    ///   2. DownloadUpdateAsync() - Download new DLL to a staging file.
    ///   3. ApplyUpdate()         - Write a swap batch script, tell user to restart.
    ///
    /// Windows locks loaded DLL files, so we cannot replace OSWTools.dll while
    /// Streamer.bot is running. We download to OSWTools.dll.pending and write
    /// a .bat file that swaps the files after Streamer.bot closes.
    /// </summary>
    public static class UpdateChecker
    {
        // ── Check ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Checks GitHub for the latest release of OSWTools. Makes a network call.
        /// Usage:
        ///   var result = await UpdateChecker.CheckAsync();
        ///   if (result.UpdateAvailable) MessageBox.Show("Update available: " + result.LatestVersion);
        /// </summary>
        public static async Task<UpdateCheckResult> CheckAsync()
        {
            try
            {
                string json;
                using (WebClient wc = new WebClient())
                {
                    // GitHub API requires a User-Agent header.
                    wc.Headers.Add("User-Agent", "OSWTools/" + OSWVersion.Current);
                    json = await wc.DownloadStringTaskAsync(OSWVersion.GitHubApiLatest);
                }

                JObject obj   = JObject.Parse(json);
                string rawTag = obj["tag_name"] != null ? obj["tag_name"].ToString() : string.Empty;
                string latest = rawTag.TrimStart('v', 'V').Trim();
                string notes  = obj["body"] != null ? obj["body"].ToString() : string.Empty;

                System.Version installed;
                System.Version latestVer;

                if (!System.Version.TryParse(OSWVersion.Current, out installed) ||
                    !System.Version.TryParse(latest, out latestVer))
                {
                    return Failure("Could not parse version strings.");
                }

                return new UpdateCheckResult
                {
                    CheckSucceeded   = true,
                    UpdateAvailable  = latestVer > installed,
                    InstalledVersion = OSWVersion.Current,
                    LatestVersion    = latest,
                    ReleaseNotes     = notes,
                    UpdateStaged     = IsPendingUpdatePresent(),
                    ErrorMessage     = string.Empty
                };
            }
            catch (Exception ex)
            {
                return Failure("Update check failed: " + ex.Message);
            }
        }

        // ── Download ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Downloads the latest OSWTools.dll from GitHub into a staging file.
        /// The actual file replacement happens in ApplyUpdate() after restart.
        /// Progress is reported as 0-100 if a progress object is provided.
        /// </summary>
        public static async Task<bool> DownloadUpdateAsync(IProgress<int> progress = null)
        {
            try
            {
                string pendingPath = GetPendingUpdatePath();

                using (WebClient wc = new WebClient())
                {
                    wc.Headers.Add("User-Agent", "OSWTools/" + OSWVersion.Current);

                    if (progress != null)
                    {
                        wc.DownloadProgressChanged += (s, e) => progress.Report(e.ProgressPercentage);
                    }

                    await wc.DownloadFileTaskAsync(OSWVersion.GitHubDllDownload, pendingPath);
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // ── Apply ─────────────────────────────────────────────────────────────────

        /// <summary>
        /// Writes a batch script that swaps the pending DLL into place after
        /// Streamer.bot closes, then launches it in the background.
        /// Returns false if no staged update exists.
        /// Tell the user to close and reopen Streamer.bot after calling this.
        /// </summary>
        public static bool ApplyUpdate()
        {
            string pendingPath = GetPendingUpdatePath();
            if (!File.Exists(pendingPath)) return false;

            string dllPath    = GetCurrentDllPath();
            string dir        = Path.GetDirectoryName(dllPath);
            string scriptPath = Path.Combine(dir, "osw_update.bat");

            // PING is used as a batch sleep: pinging localhost N times = ~N-1 seconds.
            string script =
                "@echo off\r\n" +
                "ping 127.0.0.1 -n 4 > nul\r\n" +
                "copy /Y \"" + pendingPath + "\" \"" + dllPath + "\"\r\n" +
                "del \"" + pendingPath + "\"\r\n" +
                "del \"%~f0\"\r\n";

            File.WriteAllText(scriptPath, script);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName        = scriptPath,
                WindowStyle     = System.Diagnostics.ProcessWindowStyle.Hidden,
                CreateNoWindow  = true,
                UseShellExecute = true
            });

            return true;
        }

        // ── Helpers ───────────────────────────────────────────────────────────────

        /// <summary>Returns true if a downloaded update is waiting to be applied.</summary>
        public static bool IsPendingUpdatePresent()
        {
            return File.Exists(GetPendingUpdatePath());
        }

        private static string GetPendingUpdatePath()
        {
            return Path.Combine(Path.GetDirectoryName(GetCurrentDllPath()), "OSWTools.dll.pending");
        }

        private static string GetCurrentDllPath()
        {
            return typeof(UpdateChecker).Assembly.Location;
        }

        private static UpdateCheckResult Failure(string message)
        {
            return new UpdateCheckResult
            {
                CheckSucceeded   = false,
                UpdateAvailable  = false,
                InstalledVersion = OSWVersion.Current,
                LatestVersion    = string.Empty,
                ErrorMessage     = message,
                ReleaseNotes     = string.Empty
            };
        }
    }
}

////Versioning.cs//
/// using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace OSWTools
{
    /// <summary>
    /// Stores a record of a tool that has registered with OSWLib this session.
    /// </summary>
    public class ToolRegistration
    {
        public string   ToolName      { get; set; }
        public string   ToolVersion   { get; set; }
        public string   MinDllVersion { get; set; }
        public DateTime RegisteredAt  { get; set; }
    }

    /// <summary>
    /// The result of a compatibility check between a tool and the installed DLL.
    /// </summary>
    public class CompatibilityResult
    {
        public bool   IsCompatible     { get; set; }
        public bool   IsBreakingChange { get; set; }
        public string ToolName         { get; set; }
        public string RequiredVersion  { get; set; }
        public string InstalledVersion { get; set; }
        public string Message          { get; set; }
    }

    public partial class OSWLib
    {
        // ── Registry (static — shared across all OSWLib instances) ────────────────
        private static readonly Dictionary<string, ToolRegistration> _registry
            = new Dictionary<string, ToolRegistration>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _registryLock = new object();

        // ── Registration ──────────────────────────────────────────────────────────

        /// <summary>
        /// Registers this tool with the DLL and checks version compatibility.
        /// Call once at the top of Execute().
        ///
        /// USAGE:
        ///   var lib = new OSWLib(CPH, "Achievement System");
        ///   var reg = lib.Register("3.0.0", minDllVersion: "2.0.0");
        ///   if (!reg.IsCompatible) CPH.LogWarn(reg.Message);
        /// </summary>
        public CompatibilityResult Register(string toolVersion, string minDllVersion = "1.0.0")
        {
            lock (_registryLock)
            {
                _registry[_ToolName] = new ToolRegistration
                {
                    ToolName      = _ToolName,
                    ToolVersion   = toolVersion,
                    MinDllVersion = minDllVersion,
                    RegisteredAt  = DateTime.Now
                };
            }

            CompatibilityResult result = CheckCompatibility(minDllVersion);

            if (result.IsCompatible)
                LogDebug("Registered v" + toolVersion + " — DLL v" + OSWVersion.Current + " OK.");
            else
                LogWarn(result.Message);

            return result;
        }

        // ── Compatibility ─────────────────────────────────────────────────────────

        /// <summary>
        /// Checks whether the installed DLL meets a minimum version requirement.
        /// </summary>
        public CompatibilityResult CheckCompatibility(string minDllVersion)
        {
            Version installed = ParseVersion(OSWVersion.Current);
            Version required  = ParseVersion(minDllVersion);

            if (installed == null || required == null)
            {
                return new CompatibilityResult
                {
                    IsCompatible     = false,
                    IsBreakingChange = false,
                    ToolName         = _ToolName,
                    RequiredVersion  = minDllVersion,
                    InstalledVersion = OSWVersion.Current,
                    Message          = "Could not parse version strings. Installed='"
                                       + OSWVersion.Current + "' Required='" + minDllVersion + "'"
                };
            }

            bool compatible = installed >= required;
            bool breaking   = !compatible && installed.Major < required.Major;

            string msg = compatible
                ? _ToolName + " OK (DLL v" + OSWVersion.Current + " >= required v" + minDllVersion + ")"
                : breaking
                    ? _ToolName + " requires a MAJOR OSWTools update: installed v"
                      + OSWVersion.Current + ", needs v" + minDllVersion + " or higher."
                    : _ToolName + " needs a newer OSWTools: installed v"
                      + OSWVersion.Current + ", needs v" + minDllVersion + " or higher.";

            return new CompatibilityResult
            {
                IsCompatible     = compatible,
                IsBreakingChange = breaking,
                ToolName         = _ToolName,
                RequiredVersion  = minDllVersion,
                InstalledVersion = OSWVersion.Current,
                Message          = msg
            };
        }

        // ── Diagnostics ───────────────────────────────────────────────────────────

        /// <summary>
        /// Returns a formatted report of all tools registered this session.
        /// Useful in an About / Diagnostics window.
        /// </summary>
        public static string GetDiagnosticsReport()
        {
            lock (_registryLock)
            {
                if (_registry.Count == 0) return "No tools registered this session.";

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("OSWTools v" + OSWVersion.Current + " — Registered Tools");
                sb.AppendLine(new string('-', 48));

                foreach (ToolRegistration r in _registry.Values.OrderBy(x => x.ToolName))
                {
                    Version inst = ParseVersion(OSWVersion.Current);
                    Version req  = ParseVersion(r.MinDllVersion);
                    bool ok = inst != null && req != null && inst >= req;
                    sb.AppendLine("  " + r.ToolName + " v" + r.ToolVersion
                                  + "  [" + (ok ? "OK" : "INCOMPATIBLE") + "]");
                    sb.AppendLine("    Requires DLL >= " + r.MinDllVersion
                                  + "  |  Registered: " + r.RegisteredAt.ToString("HH:mm:ss"));
                }

                return sb.ToString();
            }
        }

        /// <summary>Returns true if the named tool has registered this session.</summary>
        public static bool IsRegistered(string toolName)
        {
            lock (_registryLock) { return _registry.ContainsKey(toolName); }
        }

        // ── Internal ──────────────────────────────────────────────────────────────

        private static Version ParseVersion(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return null;
            Version result;
            return Version.TryParse(v.TrimStart('v', 'V').Trim(), out result) ? result : null;
        }
    }
}

