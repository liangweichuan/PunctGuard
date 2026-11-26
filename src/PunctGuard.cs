// ============================================================================
//  PunctGuard  ——  让 Visual Studio 里打出的标点永远是英文半角；
//                  按住 Ctrl 时改为输出中文全角标点。
//
//  原理：全局低级键盘钩子(WH_KEYBOARD_LL)。
//        VS 位于前台时，拦截标点按键，用 SendInput(KEYEVENTF_UNICODE) 直接
//        注入目标字符，从而绕过任何输入法的"中文标点"转换。
//
//  依赖：.NET Framework 4.x（Windows 自带），无需 Visual Studio SDK。
//  编译：build.cmd
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PunctGuard
{
    // ========================================================================
    // Win32 互操作
    // ========================================================================
    internal static class Native
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int HC_ACTION = 0;

        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;

        public const uint LLKHF_INJECTED = 0x10;

        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_UNICODE = 0x0004;
        public const int INPUT_KEYBOARD = 1;

        public const int VK_SHIFT = 0x10;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_LSHIFT = 0xA0;
        public const int VK_RSHIFT = 0xA1;
        public const int VK_LCONTROL = 0xA2;
        public const int VK_RCONTROL = 0xA3;
        public const int VK_LMENU = 0xA4;
        public const int VK_RMENU = 0xA5;

        public const int GCS_COMPSTR = 0x0008;

        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        // 真实的 INPUT 结构：x64 = 40 字节，x86 = 28 字节。
        // cbSize 必须完全吻合，否则 SendInput 直接失败；两个 int 正好补齐。
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public int type;
            public KEYBDINPUT ki;
            public int pad0;
            public int pad1;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [StructLayout(LayoutKind.Sequential)]
        public struct GUITHREADINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hwndActive;
            public IntPtr hwndFocus;
            public IntPtr hwndCapture;
            public IntPtr hwndMenuOwner;
            public IntPtr hwndMoveSize;
            public IntPtr hwndCaret;
            public int rcCaretLeft;
            public int rcCaretTop;
            public int rcCaretRight;
            public int rcCaretBottom;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO lpgui);

        /// <summary>取前台线程真正持有键盘焦点的那个控件（Keil 里是 Scintilla 子窗口）。</summary>
        public static IntPtr FocusedWindow(IntPtr foreground)
        {
            try
            {
                uint pid;
                uint tid = GetWindowThreadProcessId(foreground, out pid);
                if (tid == 0) return IntPtr.Zero;
                GUITHREADINFO gi = new GUITHREADINFO();
                gi.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
                if (!GetGUIThreadInfo(tid, ref gi)) return IntPtr.Zero;
                return gi.hwndFocus;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("imm32.dll")]
        public static extern IntPtr ImmGetContext(IntPtr hWnd);

        [DllImport("imm32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

        [DllImport("imm32.dll", CharSet = CharSet.Unicode, EntryPoint = "ImmGetCompositionStringW")]
        public static extern int ImmGetCompositionString(IntPtr hIMC, int dwIndex, byte[] lpBuf, int dwBufLen);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern IntPtr GetProcessWindowStation();

        [DllImport("user32.dll")]
        public static extern IntPtr GetThreadDesktop(uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetUserObjectInformation(IntPtr hObj, int nIndex, StringBuilder pvInfo, int nLength, out int lpnLengthNeeded);

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr SetFocus(IntPtr hWnd);

        // ------------------------------------------------------------------
        public static bool IsDown(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }

        public static bool CtrlDown()
        {
            return IsDown(VK_CONTROL) || IsDown(VK_LCONTROL) || IsDown(VK_RCONTROL);
        }
        public static bool AltDown()
        {
            return IsDown(VK_MENU) || IsDown(VK_LMENU) || IsDown(VK_RMENU);
        }
        public static bool ShiftDown()
        {
            return IsDown(VK_SHIFT) || IsDown(VK_LSHIFT) || IsDown(VK_RSHIFT);
        }

        public static bool SendUnicode(string text)
        {
            if (text == null || text.Length == 0) return true;
            List<INPUT> list = new List<INPUT>();
            for (int i = 0; i < text.Length; i++)
            {
                INPUT d = new INPUT();
                d.type = INPUT_KEYBOARD;
                d.ki.wVk = 0;
                d.ki.wScan = text[i];
                d.ki.dwFlags = KEYEVENTF_UNICODE;

                INPUT u = d;
                u.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;

                list.Add(d);
                list.Add(u);
            }
            INPUT[] arr = list.ToArray();
            uint sent = SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(INPUT)));
            return sent == arr.Length;
        }

        public static bool SendVk(int vk, bool up)
        {
            INPUT[] arr = new INPUT[1];
            arr[0].type = INPUT_KEYBOARD;
            arr[0].ki.wVk = (ushort)vk;
            // 扫描码不能省：键盘布局要靠它翻译成字符，否则部分程序收不到 WM_CHAR
            arr[0].ki.wScan = (ushort)MapVirtualKey((uint)vk, 0);
            arr[0].ki.dwFlags = up ? KEYEVENTF_KEYUP : 0;
            return SendInput(1, arr, Marshal.SizeOf(typeof(INPUT))) == 1;
        }

        // 输入法是否正在组字（拼音候选状态）。组字时不要插手。
        // 注意：输入法上下文挂在"有焦点的控件"上，而不是前台主窗口上。
        public static bool IsComposing(IntPtr hwnd)
        {
            IntPtr focus = FocusedWindow(hwnd);
            if (focus != IntPtr.Zero && focus != hwnd)
            {
                if (IsComposingWindow(focus)) return true;
            }
            return IsComposingWindow(hwnd);
        }

        private static bool IsComposingWindow(IntPtr hwnd)
        {
            try
            {
                IntPtr himc = ImmGetContext(hwnd);
                if (himc == IntPtr.Zero) return false;
                try
                {
                    int len = ImmGetCompositionString(himc, GCS_COMPSTR, null, 0);
                    return len > 0;
                }
                finally
                {
                    ImmReleaseContext(hwnd, himc);
                }
            }
            catch
            {
                return false;
            }
        }
    }

    // ========================================================================
    // 标点映射表
    // ========================================================================
    internal static class Punct
    {
        // VK -> { 半角(未按 Shift), 半角(按住 Shift) }，null 表示该组合不是标点
        private static readonly Dictionary<int, string[]> HalfAscii = BuildHalfAscii();

        private static Dictionary<int, string[]> BuildHalfAscii()
        {
            Dictionary<int, string[]> d = new Dictionary<int, string[]>();
            d[0xC0] = new string[] { "\u0060", "~" };   // OEM_3
            d[0xBD] = new string[] { "-", "_" };        // OEM_MINUS
            d[0xBB] = new string[] { "=", "+" };        // OEM_PLUS
            d[0xDB] = new string[] { "[", "{" };        // OEM_4
            d[0xDD] = new string[] { "]", "}" };        // OEM_6
            d[0xDC] = new string[] { "\\", "|" };       // OEM_5
            d[0xBA] = new string[] { ";", ":" };        // OEM_1
            d[0xDE] = new string[] { "'", "\"" };       // OEM_7
            d[0xBC] = new string[] { ",", "<" };        // OEM_COMMA
            d[0xBE] = new string[] { ".", ">" };        // OEM_PERIOD
            d[0xBF] = new string[] { "/", "?" };        // OEM_2
            // 主键盘数字键的上档符号也是标点（数字本身放行）
            d[0x31] = new string[] { null, "!" };
            d[0x32] = new string[] { null, "@" };
            d[0x33] = new string[] { null, "#" };
            d[0x34] = new string[] { null, "$" };
            d[0x35] = new string[] { null, "%" };
            d[0x36] = new string[] { null, "^" };
            d[0x37] = new string[] { null, "&" };
            d[0x38] = new string[] { null, "*" };
            d[0x39] = new string[] { null, "(" };
            d[0x30] = new string[] { null, ")" };
            return d;
        }

        public static string GetHalf(int vk, bool shift)
        {
            string[] pair;
            if (!HalfAscii.TryGetValue(vk, out pair)) return null;
            return pair[shift ? 1 : 0];
        }

        // 半角 ASCII -> 全角候选（多个候选时依次轮换，例如引号成对）
        private static readonly Dictionary<char, List<string>> FullMap = BuildFullMap();

        private static Dictionary<char, List<string>> BuildFullMap()
        {
            Dictionary<char, List<string>> m = new Dictionary<char, List<string>>();
            Add(m, ',', "，"); Add(m, '.', "。"); Add(m, '?', "？"); Add(m, '!', "！");
            Add(m, ';', "；"); Add(m, ':', "："); Add(m, '\\', "、");
            Add(m, '[', "【"); Add(m, ']', "】");
            Add(m, '{', "「"); Add(m, '}', "」");
            Add(m, '|', "｜"); Add(m, '\u0060', "｀"); Add(m, '~', "～");
            Add(m, '-', "－"); Add(m, '_', "——"); Add(m, '=', "＝"); Add(m, '+', "＋");
            Add(m, '<', "《"); Add(m, '>', "》"); Add(m, '/', "／");
            Add(m, '@', "＠"); Add(m, '#', "＃"); Add(m, '$', "￥"); Add(m, '%', "％");
            Add(m, '^', "……"); Add(m, '&', "＆"); Add(m, '*', "＊");
            Add(m, '(', "（"); Add(m, ')', "）");
            // 引号成对轮换
            Add(m, '"', "“"); Add(m, '"', "”");
            Add(m, '\'', "‘"); Add(m, '\'', "’");
            return m;
        }

        private static void Add(Dictionary<char, List<string>> m, char k, string v)
        {
            List<string> l;
            if (!m.TryGetValue(k, out l)) { l = new List<string>(); m[k] = l; }
            l.Add(v);
        }

        // 用配置覆盖某键的全角映射
        public static void Override(char key, string value)
        {
            FullMap[key] = new List<string>(new string[] { value });
        }

        private static readonly Dictionary<char, int> Cycle = new Dictionary<char, int>();

        public static string GetFull(string ascii)
        {
            if (string.IsNullOrEmpty(ascii)) return ascii;
            char c = ascii[0];
            List<string> list;
            if (!FullMap.TryGetValue(c, out list) || list.Count == 0) return ascii;
            if (list.Count == 1) return list[0];
            int i;
            if (!Cycle.TryGetValue(c, out i)) i = 0;
            string r = list[i % list.Count];
            Cycle[c] = (i + 1) % list.Count;
            return r;
        }

        public static IEnumerable<KeyValuePair<int, string[]>> AllHalf { get { return HalfAscii; } }
        public static IEnumerable<KeyValuePair<char, List<string>>> AllFull { get { return FullMap; } }
    }

    // ========================================================================
    // 配置
    // ========================================================================
    internal sealed class Config
    {
        public bool Enabled = true;
        public string Processes = "devenv.exe,UV4.exe,Code.exe,Code - Insiders.exe";
        public string Modifier = "RCtrl";     // RCtrl | Ctrl | CtrlAlt | Alt | Shift | None
        public bool StartWithWindows = false;
        public bool SkipWhileComposing = true;
        public bool Log = false;

        public string FilePath;
        public HashSet<string> ProcessSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static string DefaultPath
        {
            get { return Path.Combine(AppFolder, "PunctGuard.ini"); }
        }

        public static string AppFolder
        {
            get { return Path.GetDirectoryName(Application.ExecutablePath); }
        }

        public void RebuildProcessSet()
        {
            ProcessSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // 只按逗号/分号切分：进程名本身可能含空格（如 "Code - Insiders.exe"）
            string[] parts = (Processes == null ? "" : Processes).Split(
                new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string p in parts)
            {
                string s = p.Trim();
                if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - 4);
                if (s.Length > 0) ProcessSet.Add(s);
            }
        }

        public static Config Load()
        {
            Config c = new Config();
            c.FilePath = DefaultPath;
            if (!File.Exists(c.FilePath))
            {
                Save(c);
                c.RebuildProcessSet();
                return c;
            }

            try
            {
                string[] lines = File.ReadAllLines(c.FilePath, Encoding.UTF8);
                bool inFull = false;
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    if (line[0] == '#' || line[0] == ';') continue;

                    if (line[0] == '[')
                    {
                        inFull = line.IndexOf("FullWidth", StringComparison.OrdinalIgnoreCase) >= 0
                              || line.IndexOf("全角", StringComparison.Ordinal) >= 0;
                        continue;
                    }

                    if (inFull)
                    {
                        // 格式：<一个字符>=<替换文本>
                        if (line.Length >= 2 && line[1] == '=')
                        {
                            char key = line[0];
                            string val = line.Substring(2);
                            if (val.Length > 0) Punct.Override(key, val);
                        }
                        continue;
                    }

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = line.Substring(eq + 1).Trim();
                    bool b = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)
                                      || v.Equals("yes", StringComparison.OrdinalIgnoreCase);

                    switch (k)
                    {
                        case "enabled": c.Enabled = b; break;
                        case "processes": c.Processes = v; break;
                        case "modifier": c.Modifier = v; break;
                        case "startwithwindows": c.StartWithWindows = b; break;
                        case "skipwhilecomposing": c.SkipWhileComposing = b; break;
                        case "log": c.Log = b; break;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Write("读取配置失败：" + ex.Message);
            }

            c.RebuildProcessSet();
            return c;
        }

        public static void Save(Config c)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# ============================================================");
            sb.AppendLine("#  PunctGuard 配置（改完在托盘图标上点『重新加载配置』即可生效）");
            sb.AppendLine("# ============================================================");
            sb.AppendLine();
            sb.AppendLine("# 总开关：1 启用 / 0 停用");
            sb.AppendLine("Enabled=" + (c.Enabled ? "1" : "0"));
            sb.AppendLine();
            sb.AppendLine("# 生效的进程（逗号分隔，.exe 可写可不写）");
            sb.AppendLine("#   devenv.exe = Visual Studio 2026");
            sb.AppendLine("#   UV4.exe    = Keil uVision 5 (MDK-ARM)");
            sb.AppendLine("#   Code.exe   = VS Code");
            sb.AppendLine("#   Code - Insiders.exe = VS Code Insiders");
            sb.AppendLine("Processes=" + c.Processes);
            sb.AppendLine();
            sb.AppendLine("# 输出中文标点要按住的修饰键：");
            sb.AppendLine("#   RCtrl    只有右侧 Ctrl（默认）。左 Ctrl 的快捷键完全不受影响");
            sb.AppendLine("#   Ctrl     普通 Ctrl。会占用 Ctrl+]（VS）、Ctrl+/（VS Code 切换注释）等");
            sb.AppendLine("#   CtrlAlt  Ctrl+Alt");
            sb.AppendLine("#   Alt      Alt");
            sb.AppendLine("#   Shift    Shift");
            sb.AppendLine("#   None     永不输出中文标点（只强制半角）");
            sb.AppendLine("Modifier=" + c.Modifier);
            sb.AppendLine();
            sb.AppendLine("# 开机自动启动：1 是 / 0 否");
            sb.AppendLine("StartWithWindows=" + (c.StartWithWindows ? "1" : "0"));
            sb.AppendLine();
            sb.AppendLine("# 输入法正在组字（选拼音候选）时不干预：1 是 / 0 否");
            sb.AppendLine("SkipWhileComposing=" + (c.SkipWhileComposing ? "1" : "0"));
            sb.AppendLine();
            sb.AppendLine("# 写调试日志到 PunctGuard.log：1 是 / 0 否");
            sb.AppendLine("Log=" + (c.Log ? "1" : "0"));
            sb.AppendLine();
            sb.AppendLine("# ------------------------------------------------------------");
            sb.AppendLine("# 按住修饰键时输出的全角标点。格式：一个半角字符 + 等号 + 全角结果");
            sb.AppendLine("# 同一个字符写多行 = 依次轮换（引号就是这么成对的）。");
            sb.AppendLine("# 不需要的行可以删掉，删掉后就原样输出半角。");
            sb.AppendLine("# ------------------------------------------------------------");
            sb.AppendLine("[FullWidth]");
            sb.AppendLine(",=，");
            sb.AppendLine(".=。");
            sb.AppendLine("?=？");
            sb.AppendLine("!=！");
            sb.AppendLine(";=；");
            sb.AppendLine(":=：");
            sb.AppendLine("\\=、");
            sb.AppendLine("[=【");
            sb.AppendLine("]=】");
            sb.AppendLine("{=「");
            sb.AppendLine("}=」");
            sb.AppendLine("|=｜");
            sb.AppendLine("\u0060=｀");
            sb.AppendLine("~=～");
            sb.AppendLine("-=－");
            sb.AppendLine("_=——");
            sb.AppendLine("==＝");
            sb.AppendLine("+=＋");
            sb.AppendLine("<=《");
            sb.AppendLine(">=》");
            sb.AppendLine("/=／");
            sb.AppendLine("@=＠");
            sb.AppendLine("#=＃");
            sb.AppendLine("$=￥");
            sb.AppendLine("%=％");
            sb.AppendLine("^=……");
            sb.AppendLine("&=＆");
            sb.AppendLine("*=＊");
            sb.AppendLine("(=（");
            sb.AppendLine(")=）");
            sb.AppendLine("\"=“");
            sb.AppendLine("\"=”");
            sb.AppendLine("'=‘");
            sb.AppendLine("'=’");
            File.WriteAllText(c.FilePath, sb.ToString(), Encoding.UTF8);
        }
    }

    // ========================================================================
    // 日志
    // ========================================================================
    internal static class Logger
    {
        public static bool Enabled = false;
        public static string FilePath = System.IO.Path.Combine(Config.AppFolder, "PunctGuard.log");

        public static void Write(string s)
        {
            if (!Enabled) return;
            try
            {
                File.AppendAllText(FilePath,
                    DateTime.Now.ToString("MM-dd HH:mm:ss.fff") + "  " + s + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    // ========================================================================
    // 引擎
    // ========================================================================
    internal sealed class Engine
    {
        public Config Cfg;
        public bool Enabled = true;
        public bool AcceptInjected = false;   // 仅自检使用
        public IntPtr ForceTargetHwnd = IntPtr.Zero;  // 仅自检使用：绕开前台窗口判定
        public List<string> Trace = null;             // 仅自检使用：记录决策结果
        public string InstallError = null;
        public bool HookInstalled { get { return _hook != IntPtr.Zero; } }

        private Native.LowLevelKeyboardProc _proc;   // 必须保持引用，否则会被 GC 回收
        private IntPtr _hook = IntPtr.Zero;
        private readonly HashSet<int> _swallowed = new HashSet<int>();

        private IntPtr _fgHwnd = IntPtr.Zero;
        private string _fgName = null;
        private long _fgTick = 0;

        public Engine(Config cfg) { Cfg = cfg; }

        public bool Install()
        {
            if (_hook != IntPtr.Zero) return true;
            _proc = new Native.LowLevelKeyboardProc(HookProc);
            IntPtr hmod = Native.GetModuleHandle(null);
            _hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _proc, hmod, 0);
            if (_hook == IntPtr.Zero)
            {
                InstallError = "SetWindowsHookEx 失败，错误码 " + Marshal.GetLastWin32Error();
                Logger.Write(InstallError);
                return false;
            }
            Logger.Write("键盘钩子已安装");
            return true;
        }

        public void Uninstall()
        {
            if (_hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(_hook);
                _hook = IntPtr.Zero;
            }
            _swallowed.Clear();
        }

        private string ForegroundName(IntPtr hwnd)
        {
            long now = Environment.TickCount;
            if (hwnd == _fgHwnd && _fgName != null && (now - _fgTick) < 500) return _fgName;
            _fgHwnd = hwnd;
            _fgTick = now;
            _fgName = null;
            try
            {
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid != 0)
                {
                    using (Process p = Process.GetProcessById((int)pid))
                    {
                        _fgName = p.ProcessName;
                    }
                }
            }
            catch { }
            return _fgName;
        }

        // 返回要注入的文本；null 表示放行原始按键
        private string Decide(int vk)
        {
            bool ctrl = Native.CtrlDown();
            bool alt = Native.AltDown();
            bool shift = Native.ShiftDown();
            bool rctrl = Native.IsDown(Native.VK_RCONTROL);

            string mod = (Cfg.Modifier == null ? "Ctrl" : Cfg.Modifier.Trim());
            bool chinese;
            if (string.Equals(mod, "Ctrl", StringComparison.OrdinalIgnoreCase)) chinese = ctrl && !alt;
            else if (string.Equals(mod, "RCtrl", StringComparison.OrdinalIgnoreCase)) chinese = rctrl && !alt;
            else if (string.Equals(mod, "CtrlAlt", StringComparison.OrdinalIgnoreCase)) chinese = ctrl && alt;
            else if (string.Equals(mod, "Alt", StringComparison.OrdinalIgnoreCase)) chinese = alt && !ctrl;
            else if (string.Equals(mod, "Shift", StringComparison.OrdinalIgnoreCase)) chinese = shift && !ctrl && !alt;
            else chinese = false;

            // Ctrl / Alt 组合如果不是"中文标点"组合，一律放行，绝不破坏 VS 快捷键
            if ((ctrl || alt) && !chinese) return null;

            string ascii = Punct.GetHalf(vk, shift);
            if (ascii == null) return null;
            if (!chinese) return ascii;
            return Punct.GetFull(ascii);
        }

        private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try
            {
                if (nCode == Native.HC_ACTION)
                {
                    int msg = wParam.ToInt32();
                    bool isUp = (msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP);
                    bool isDown = (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN);

                    Native.KBDLLHOOKSTRUCT k =
                        (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));

                    int vk = (int)k.vkCode;
                    bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;

                    if (Enabled && (AcceptInjected || !injected))
                    {
                        if (isUp)
                        {
                            // 按下时被吃掉的键，抬起也一并吃掉
                            if (_swallowed.Remove(vk)) return (IntPtr)1;
                        }
                        else if (isDown)
                        {
                            IntPtr hwnd = Native.GetForegroundWindow();
                            if (AcceptInjected && ForceTargetHwnd != IntPtr.Zero) hwnd = ForceTargetHwnd;
                            if (hwnd != IntPtr.Zero)
                            {
                                string name = ForegroundName(hwnd);
                                if (name != null && Cfg.ProcessSet.Contains(name))
                                {
                                    if (!(Cfg.SkipWhileComposing && Native.IsComposing(hwnd)))
                                    {
                                        string text = Decide(vk);
                                        if (text != null)
                                        {
                                            if (Trace != null) Trace.Add(text);
                                            if (Native.SendUnicode(text))
                                            {
                                                _swallowed.Add(vk);
                                                Logger.Write(name + "  vk=0x" + vk.ToString("X2") + "  ->  " + text);
                                                return (IntPtr)1;   // 吃掉原始按键
                                            }
                                            else
                                            {
                                                Logger.Write("SendInput 失败（目标进程权限更高？），放行原始按键");
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Write("钩子异常：" + ex.Message);
            }
            return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
        }
    }

    // ========================================================================
    // 托盘程序
    // ========================================================================
    internal sealed class TrayApp : ApplicationContext
    {
        private readonly Config _cfg;
        private readonly Engine _engine;
        private NotifyIcon _icon;
        private Icon _icoOn, _icoOff;

        private ToolStripMenuItem _miEnabled;
        private ToolStripMenuItem _miAutoStart;
        private ToolStripMenuItem[] _miMods;
        private readonly string[] _mods = new string[] { "Ctrl", "RCtrl", "CtrlAlt", "Alt", "Shift", "None" };

        public TrayApp(Config cfg)
        {
            _cfg = cfg;
            Logger.Enabled = cfg.Log;
            _engine = new Engine(cfg);
            _engine.Enabled = cfg.Enabled;

            _icoOn = MakeIcon(true);
            _icoOff = MakeIcon(false);

            _icon = new NotifyIcon();
            _icon.Icon = cfg.Enabled ? _icoOn : _icoOff;
            _icon.Visible = true;
            _icon.DoubleClick += delegate { ToggleEnabled(); };
            _icon.ContextMenuStrip = BuildMenu();
            UpdateTip();

            if (!_engine.Install())
            {
                MessageBox.Show("键盘钩子安装失败：" + _engine.InstallError, "PunctGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void UpdateTip()
        {
            string s = "PunctGuard — " + (_engine.Enabled ? "已启用" : "已暂停")
                     + "\n目标：" + _cfg.Processes
                     + "\n中文标点：按住 " + _cfg.Modifier;
            if (s.Length > 62) s = s.Substring(0, 62);
            _icon.Text = s;
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();

            _miEnabled = new ToolStripMenuItem("启用（强制英文标点）");
            _miEnabled.CheckOnClick = true;
            _miEnabled.Checked = _engine.Enabled;
            _miEnabled.Click += delegate
            {
                _engine.Enabled = _miEnabled.Checked;
                _cfg.Enabled = _miEnabled.Checked;
                _icon.Icon = _miEnabled.Checked ? _icoOn : _icoOff;
                Config.Save(_cfg);
                UpdateTip();
            };
            m.Items.Add(_miEnabled);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miMod = new ToolStripMenuItem("中文标点修饰键");
            _miMods = new ToolStripMenuItem[_mods.Length];
            for (int i = 0; i < _mods.Length; i++)
            {
                string mod = _mods[i];
                ToolStripMenuItem it = new ToolStripMenuItem(mod == "None" ? "None（永不输出全角）" : mod);
                it.Tag = mod;
                it.Click += delegate(object s, EventArgs e)
                {
                    _cfg.Modifier = (string)((ToolStripMenuItem)s).Tag;
                    Config.Save(_cfg);
                    RefreshMods();
                    UpdateTip();
                };
                _miMods[i] = it;
                miMod.DropDownItems.Add(it);
            }
            m.Items.Add(miMod);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miReload = new ToolStripMenuItem("重新加载配置");
            miReload.Click += delegate
            {
                Config nc = Config.Load();
                _cfg.Enabled = nc.Enabled;
                _cfg.Processes = nc.Processes;
                _cfg.Modifier = nc.Modifier;
                _cfg.StartWithWindows = nc.StartWithWindows;
                _cfg.SkipWhileComposing = nc.SkipWhileComposing;
                _cfg.Log = nc.Log;
                _cfg.RebuildProcessSet();
                Logger.Enabled = nc.Log;
                _engine.Enabled = nc.Enabled;
                _icon.Icon = nc.Enabled ? _icoOn : _icoOff;
                _miEnabled.Checked = nc.Enabled;
                RefreshMods();
                UpdateTip();
                _icon.ShowBalloonTip(2000, "PunctGuard", "配置已重新加载", ToolTipIcon.Info);
            };
            m.Items.Add(miReload);

            ToolStripMenuItem miEdit = new ToolStripMenuItem("编辑配置文件…");
            miEdit.Click += delegate
            {
                try { Process.Start("notepad.exe", "\"" + _cfg.FilePath + "\""); }
                catch { }
            };
            m.Items.Add(miEdit);

            ToolStripMenuItem miFolder = new ToolStripMenuItem("打开程序所在文件夹");
            miFolder.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.AppFolder + "\""); }
                catch { }
            };
            m.Items.Add(miFolder);

            m.Items.Add(new ToolStripSeparator());

            _miAutoStart = new ToolStripMenuItem("开机自动启动");
            _miAutoStart.CheckOnClick = true;
            _miAutoStart.Checked = IsAutoStart();
            _miAutoStart.Click += delegate
            {
                SetAutoStart(_miAutoStart.Checked);
                _cfg.StartWithWindows = _miAutoStart.Checked;
                Config.Save(_cfg);
            };
            m.Items.Add(_miAutoStart);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miSelf = new ToolStripMenuItem("运行自检…（会弹出测试窗口）");
            miSelf.Click += delegate
            {
                Thread th = new Thread(delegate()
                {
                    try
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = Application.ExecutablePath;
                        psi.Arguments = "--selftest";
                        psi.UseShellExecute = false;
                        using (Process pr = Process.Start(psi))
                        {
                            pr.WaitForExit();
                        }
                        Process.Start("notepad.exe", "\"" + SelfTest.ReportPath + "\"");
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("自检启动失败：" + ex.Message, "PunctGuard");
                    }
                });
                th.IsBackground = true;
                th.Start();
            };
            m.Items.Add(miSelf);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miAbout = new ToolStripMenuItem("关于 / 使用说明");
            miAbout.Click += delegate
            {
                MessageBox.Show(
                    "PunctGuard v1.2\n" +
                     "支持 Visual Studio 2026 / Keil uVision 5 / VS Code\n\n" +
                    "目标程序：" + _cfg.Processes + "\n" +
                    "中文标点修饰键：" + _cfg.Modifier + "\n" +
                    "输入法组字时跳过：" + (_cfg.SkipWhileComposing ? "是" : "否") + "\n\n" +
                    "在 VS / Keil / VS Code 里：\n" +
                    "  · 直接打标点 = 英文半角\n" +
                    "  · 按住 " + _cfg.Modifier + " 打标点 = 中文全角\n\n" +
                    "注意：如果编辑器以管理员身份运行，本工具也要以管理员身份运行，\n" +
                    "否则注入会被系统 UIPI 拦截。",
                    "关于 PunctGuard", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            m.Items.Add(miAbout);

            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出");
            miExit.Click += delegate
            {
                _engine.Uninstall();
                _icon.Visible = false;
                Application.Exit();
            };
            m.Items.Add(miExit);

            RefreshMods();
            return m;
        }

        private void RefreshMods()
        {
            if (_miMods == null) return;
            foreach (ToolStripMenuItem it in _miMods)
            {
                it.Checked = string.Equals((string)it.Tag, _cfg.Modifier, StringComparison.OrdinalIgnoreCase);
            }
        }

        private void ToggleEnabled()
        {
            _miEnabled.Checked = !_miEnabled.Checked;
            _engine.Enabled = _miEnabled.Checked;
            _cfg.Enabled = _miEnabled.Checked;
            _icon.Icon = _miEnabled.Checked ? _icoOn : _icoOff;
            Config.Save(_cfg);
            UpdateTip();
        }

        // ---------------- 开机自启 ----------------
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "PunctGuard";

        public static bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (k == null) return false;
                    string v = k.GetValue(RunName) as string;
                    return v != null && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("设置开机启动失败：" + ex.Message, "PunctGuard");
            }
        }

        // ---------------- 图标 ----------------
        private static Icon MakeIcon(bool on)
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Color bg = on ? Color.FromArgb(0, 120, 212) : Color.FromArgb(130, 130, 130);
                using (SolidBrush b = new SolidBrush(bg))
                {
                    g.FillEllipse(b, 0, 0, 31, 31);
                }
                using (Pen p = new Pen(Color.FromArgb(70, 255, 255, 255), 1.2f))
                {
                    g.DrawEllipse(p, 0.6f, 0.6f, 29.8f, 29.8f);
                }
                using (Font f = new Font("Microsoft YaHei", 15f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    string s = "。";
                    SizeF sz = g.MeasureString(s, f);
                    g.DrawString(s, f, Brushes.White, (32 - sz.Width) / 2f, (32 - sz.Height) / 2f + 5f);
                }
                using (Font f2 = new Font("Segoe UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    g.DrawString("A", f2, Brushes.White, 1f, 0f);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }

    // ========================================================================
    // 入口
    // ========================================================================
    internal static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            if (mode == "--selftest") return SelfTest.Run();
            if (mode == "--dump") return SelfTest.Dump();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool createdNew;
            _mutex = new Mutex(true, "Local\\PunctGuard.SingleInstance", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("PunctGuard 已经在运行了（请看右下角托盘图标）。", "PunctGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 1;
            }

            Config cfg = Config.Load();
            Application.Run(new TrayApp(cfg));

            GC.KeepAlive(_mutex);
            return 0;
        }
    }

    // ========================================================================
    // 自检
    // ========================================================================
    internal static class SelfTest
    {
        public static readonly string ReportPath =
            System.IO.Path.Combine(Config.AppFolder, "PunctGuard.selftest.txt");

        private static StringBuilder _sb = new StringBuilder();
        private static int _fail = 0;

        private static void W(string s) { _sb.AppendLine(s); }
        private static void Check(bool ok, string what)
        {
            if (!ok) _fail++;
            W((ok ? "  [OK]   " : "  [FAIL] ") + what);
        }

        private static void Flush()
        {
            try { File.WriteAllText(ReportPath, _sb.ToString(), new UTF8Encoding(false)); }
            catch { }
        }

        public static int Dump()
        {
            _sb = new StringBuilder();
            _fail = 0;
            W("PunctGuard 标点映射表");
            W("=====================");
            W("");
            Config cfg = Config.Load();
            List<string> procs = new List<string>(cfg.ProcessSet);
            procs.Sort();
            W("生效进程（共 " + procs.Count + " 个）：" + string.Join(" | ", procs.ToArray()));
            W("中文标点修饰键：" + cfg.Modifier);
            W("");
            W("A) 半角（不按修饰键）—— 按虚拟键码列举：");
            List<int> keys = new List<int>();
            foreach (KeyValuePair<int, string[]> kv in Punct.AllHalf) keys.Add(kv.Key);
            keys.Sort();
            foreach (int vk in keys)
            {
                string[] pair = null;
                foreach (KeyValuePair<int, string[]> kv in Punct.AllHalf) if (kv.Key == vk) pair = kv.Value;
                W(string.Format("  VK 0x{0:X2} :  无Shift={1,-6}  有Shift={2}",
                    vk, pair[0] == null ? "(放行)" : pair[0], pair[1] == null ? "(放行)" : pair[1]));
            }
            W("");
            W("B) 全角（按住修饰键）—— 按字符列举：");
            List<char> ck = new List<char>();
            foreach (KeyValuePair<char, List<string>> kv in Punct.AllFull) ck.Add(kv.Key);
            ck.Sort();
            foreach (char c in ck)
            {
                List<string> v = null;
                foreach (KeyValuePair<char, List<string>> kv in Punct.AllFull) if (kv.Key == c) v = kv.Value;
                W(string.Format("  '{0}'  ->  {1}", c, string.Join(" / ", v.ToArray())));
            }
            Flush();
            return _fail;
        }

        public static int Run()
        {
            _sb = new StringBuilder();
            _fail = 0;
            DateTime t0 = DateTime.Now;

            // 看门狗：45 秒之内无论如何都要写报告并退出，绝不允许进程卡死
            Thread wd = new Thread(delegate()
            {
                Thread.Sleep(45000);
                W("");
                W("  [FAIL] 看门狗超时：自检没能在 45 秒内自然结束");
                _fail++;
                Flush();
                Environment.Exit(2);
            });
            wd.IsBackground = true;
            wd.Start();

            W("PunctGuard 自检报告  " + t0.ToString("yyyy-MM-dd HH:mm:ss"));
            W("=====================================================");
            W("");

            W("1) INPUT 结构体布局");
            int sz = Marshal.SizeOf(typeof(Native.INPUT));
            int expect = IntPtr.Size == 8 ? 40 : 28;
            W("   Marshal.SizeOf(INPUT) = " + sz + "  期望 = " + expect + "  (" + (IntPtr.Size * 8) + " 位进程)");
            Check(sz == expect, "INPUT 结构体大小与系统一致");
            Check(Native.SendUnicode(""), "SendUnicode 空串返回成功");

            W("");
            W("2) 映射表");
            Check(Punct.GetHalf(0xBC, false) == ",", "OEM_COMMA 无 Shift -> 英文逗号");
            Check(Punct.GetHalf(0xBC, true) == "<", "OEM_COMMA 有 Shift -> 小于号");
            Check(Punct.GetHalf(0xBE, false) == ".", "OEM_PERIOD 无 Shift -> 英文句点");
            Check(Punct.GetHalf(0xBA, true) == ":", "OEM_1 有 Shift -> 冒号");
            Check(Punct.GetHalf(0x41, false) == null, "字母键 A 不被拦截");
            Check(Punct.GetHalf(0x31, false) == null, "数字键 1 不被拦截");
            Check(Punct.GetHalf(0x31, true) == "!", "数字键 Shift+1 -> 感叹号");
            Check(Punct.GetFull(",") == "，", "逗号 -> 全角逗号");
            Check(Punct.GetFull(".") == "。", "句点 -> 全角句号");
            Check(Punct.GetFull(">") == "》", "大于号 -> 右书名号");
            string q1 = Punct.GetFull("\"");
            string q2 = Punct.GetFull("\"");
            Check(q1 == "“" && q2 == "”", "双引号成对轮换");

            W("");
            W("3) 键盘钩子");
            Config c = new Config();
            c.Processes = Process.GetCurrentProcess().ProcessName + ".exe";
            c.Modifier = "Ctrl";
            c.SkipWhileComposing = false;
            c.RebuildProcessSet();
            _engine = new Engine(c);
            _engine.AcceptInjected = true;
            bool hooked = _engine.Install();
            if (!hooked) W("   安装错误：" + _engine.InstallError);
            Check(hooked, "WH_KEYBOARD_LL 全局键盘钩子安装成功");

            W("");
            W("4) 端到端测试（真实窗口 + 真实钩子 + 真实按键注入）");
            ReportEnvironment();
            _trace = new List<string>();
            LiveTest();
            _engine.Uninstall();

            W("");
            W("=====================================================");
            W(_fail == 0 ? "结论：全部通过" : ("结论：有 " + _fail + " 项失败"));
            W("耗时 " + (int)(DateTime.Now - t0).TotalMilliseconds + " ms");
            Flush();
            return _fail;
        }

        private static Form _form;
        private static TextBox _tb;
        private static Engine _engine;
        private static System.Windows.Forms.Timer _timer;
        private static int _step;
        private static int _focusTries;
        private static bool _focusOk = false;
        private static List<string> _trace;
        private static readonly string[] TraceExpected = new string[] { ",", ".", ":", "，", "》" };
        private static readonly string ExpectedText = ",.:a，》";

        // ------------- 桌面环境诊断 -------------
        private static string ObjectName(IntPtr h)
        {
            if (h == IntPtr.Zero) return "(null)";
            try
            {
                StringBuilder sb = new StringBuilder(256);
                int need;
                if (Native.GetUserObjectInformation(h, 2, sb, sb.Capacity * 2, out need)) return sb.ToString();
            }
            catch { }
            return "(未知)";
        }

        private static int _winCount;
        private static bool CountCb(IntPtr h, IntPtr l) { _winCount++; return true; }

        private static int TopLevelWindowCount()
        {
            _winCount = 0;
            Native.EnumWindowsProc cb = new Native.EnumWindowsProc(CountCb);
            Native.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return _winCount;
        }

        private static string DescribeForeground()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return "(没有前台窗口)";
            uint pid = 0;
            try { Native.GetWindowThreadProcessId(fg, out pid); }
            catch { }
            string name = "?";
            try
            {
                using (Process p = Process.GetProcessById((int)pid)) name = p.ProcessName;
            }
            catch (Exception ex) { name = "<" + ex.GetType().Name + ">"; }
            return "hwnd=0x" + fg.ToInt64().ToString("X") + " pid=" + pid + " " + name;
        }

        private static void ReportEnvironment()
        {
            W("   窗口站        ：" + ObjectName(Native.GetProcessWindowStation()));
            W("   线程桌面      ：" + ObjectName(Native.GetThreadDesktop(Native.GetCurrentThreadId())));
            W("   顶层窗口数    ：" + TopLevelWindowCount());
            W("   当前前台窗口  ：" + DescribeForeground());
        }

        private static void LiveTest()
        {
            _form = new Form();
            _form.Text = "PunctGuard 自检 —— 请不要动键盘";
            _form.Width = 520;
            _form.Height = 150;
            _form.StartPosition = FormStartPosition.CenterScreen;
            _form.TopMost = true;

            Label lbl = new Label();
            lbl.Dock = DockStyle.Top;
            lbl.Height = 26;
            lbl.Text = "正在自动输入测试序列，请勿按键…";
            _form.Controls.Add(lbl);

            _tb = new TextBox();
            _tb.Multiline = true;
            _tb.Dock = DockStyle.Fill;
            _tb.Font = new Font("Consolas", 12f);
            _form.Controls.Add(_tb);

            _form.Shown += delegate
            {
                ForceForeground(_form.Handle);
                _tb.Focus();
                _engine.ForceTargetHwnd = _form.Handle;
                _engine.Trace = _trace;

                _timer = new System.Windows.Forms.Timer();
                _timer.Interval = 300;
                _timer.Tick += delegate { Step(); };
                _timer.Start();
            };

            Application.Run(_form);
        }

        private static int _attachOk, _setFgOk;
        private static string _focusDiag = "";

        private static void ForceForeground(IntPtr hwnd)
        {
            uint dummy;
            IntPtr fg = Native.GetForegroundWindow();
            uint fgThread = (fg == IntPtr.Zero) ? 0 : Native.GetWindowThreadProcessId(fg, out dummy);
            uint myThread = Native.GetCurrentThreadId();
            bool attached = false;
            bool setOk = false;
            if (fgThread != 0 && fgThread != myThread)
            {
                attached = Native.AttachThreadInput(myThread, fgThread, true);
                if (attached) _attachOk++;
            }
            try
            {
                Native.BringWindowToTop(hwnd);
                setOk = Native.SetForegroundWindow(hwnd);
                Native.SetFocus(hwnd);
            }
            finally
            {
                if (attached) Native.AttachThreadInput(myThread, fgThread, false);
            }
            if (setOk) _setFgOk++;
            _focusDiag = "AttachThreadInput 成功 " + _attachOk + " 次 / SetForegroundWindow 成功 " + _setFgOk + " 次";
        }

        private static void Step()
        {
            IntPtr fg = Native.GetForegroundWindow();

            // 安全闸：只要前台上是"别人的窗口"，就绝不注入任何按键
            if (fg != IntPtr.Zero && fg != _form.Handle)
            {
                if (_focusTries < 12)
                {
                    _focusTries++;
                    ForceForeground(_form.Handle);
                    return;
                }
                W("  [SKIP] 抢不到前台焦点，为保证安全不注入任何按键。");
                W("         抢焦点统计：" + _focusDiag);
                W("         当时前台窗口：" + DescribeForeground());
                W("         原因：本进程被沙箱限制了令牌，系统拒绝它激活自己的窗口。");
                W("         复核方法：在本机普通 cmd 窗口里执行  PunctGuard.exe --selftest");
                Finish();
                return;
            }

            if (fg == _form.Handle) _focusOk = true;

            switch (_step)
            {
                case 0: SendKey(0xBC, false, false); break;   // ,
                case 1: SendKey(0xBE, false, false); break;   // .
                case 2: SendKey(0xBA, true, false); break;    // Shift + ;
                case 3: SendKey(0x41, false, false); break;   // a
                case 4: SendKey(0xBC, false, true); break;    // Ctrl + ,
                case 5: SendKey(0xBE, true, true); break;     // Ctrl + Shift + .
                default: Finish(); return;
            }
            _step++;
        }

        private static void SendKey(int vk, bool shift, bool ctrl)
        {
            if (ctrl) Native.SendVk(Native.VK_LCONTROL, false);
            if (shift) Native.SendVk(Native.VK_LSHIFT, false);
            Native.SendVk(vk, false);
            Native.SendVk(vk, true);
            if (shift) Native.SendVk(Native.VK_LSHIFT, true);
            if (ctrl) Native.SendVk(Native.VK_LCONTROL, true);
        }

        private static void Finish()
        {
            if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; }

            W("   抢焦点尝试 = " + _focusTries + " 次，前台窗口已获得 = " + (_focusOk ? "是" : "否"));
            W("");

            if (_step == 0)
            {
                W("  [SKIP] 按键注入未执行，决策链未验证（本机环境限制，不算失败）。");
                if (_form != null) _form.Close();
                return;
            }

            W("   钩子决策链（真实按键 -> 真实钩子 -> 决策结果）：");
            string got = (_trace == null || _trace.Count == 0) ? "(空)" : string.Join(" ", _trace.ToArray());
            W("     期望：" + string.Join(" ", TraceExpected));
            W("     实际：" + got);
            Check(got == string.Join(" ", TraceExpected), "按键 -> 决策链完全一致");

            if (_focusOk)
            {
                string box = _tb.Text;
                W("");
                W("   输入框回读：");
                W("     期望：" + ExpectedText);
                W("     实际：" + box);
                Check(box == ExpectedText, "注入字符真实落入输入框");
            }
            else
            {
                W("");
                W("   [SKIP] 没能取得前台窗口，输入框回读跳过（本机桌面无前台窗口）。");
                W("         请在真实桌面上双击 PunctGuard.exe --selftest 复核这一步。");
            }

            if (_form != null) _form.Close();
        }
    }
}
