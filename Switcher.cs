using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Linq;
using System.Management;

class Switcher : Form
{
    static string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexProfilesCN");
    static string languageFile = Path.Combine(root, "language.txt");
    static bool english = File.Exists(languageFile)
        ? File.ReadAllText(languageFile).Trim() == "en"
        : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "zh";
    static string L(string zh, string en) { return english ? en : zh; }
    void ChangeLanguage()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(languageFile, english ? "zh" : "en");
        english = !english;
        SuspendLayout();
        panel.Controls.Clear();
        items.Clear();
        Controls.Remove(panel);
        while (Controls.Count > 0) Controls[0].Dispose();
        BuildView();
        var menu = tray.ContextMenuStrip.Items;
        menu[0].Text = L("打开管理器", "Show manager");
        menu[1].Text = L("立即同步", "Sync now");
        menu[2].Text = L("退出并停止同步", "Quit and stop syncing");
        tray.Text = L("Codex 双向同步 · 双击打开", "Codex sync · Double-click to open");
        ResumeLayout();
        scan();
        syncAll();
    }
    static string app;
    static string dir(int i)
    {
        return Path.Combine(root, "Profile" + i);
    }

    static string data(int i)
    {
        return Path.Combine(dir(i), "Desktop");
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr h, int n);
    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr h);
    static string locate()
    {
        foreach (var p in Process.GetProcessesByName("ChatGPT"))
            try
            {
                var f = p.MainModule.FileName;
                if (f.ToLowerInvariant().Contains(@"\openai.codex_"))
                    return f;
            }
            catch
            {
            }

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"(Get-AppxPackage OpenAI.Codex).InstallLocation\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        using (var p = Process.Start(psi))
        {
            return Path.Combine(p.StandardOutput.ReadToEnd().Trim(), @"app\ChatGPT.exe");
        }
    }

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_open_v2(byte[] f, out IntPtr db, int flags, IntPtr v);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int len, out IntPtr stmt, IntPtr tail);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_step(IntPtr stmt);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern int sqlite3_close(IntPtr db);
    static string latest()
    {
        IntPtr db = IntPtr.Zero, st = IntPtr.Zero;
        try
        {
            if (sqlite3_open_v2(System.Text.Encoding.UTF8.GetBytes(Path.Combine(home, "state_5.sqlite") + "\0"), out db, 1, IntPtr.Zero) != 0)
                return null;
            var sql = System.Text.Encoding.UTF8.GetBytes("SELECT id FROM threads WHERE archived=0 AND source='vscode' AND attached_thread_parent_id IS NULL ORDER BY updated_at_ms DESC LIMIT 1\0");
            if (sqlite3_prepare_v2(db, sql, -1, out st, IntPtr.Zero) == 0 && sqlite3_step(st) == 100)
            {
                Guid g;
                if (Guid.TryParse(Marshal.PtrToStringUni(sqlite3_column_text16(st, 0)), out g))
                    return g.ToString();
            }
        }
        catch
        {
        }
        finally
        {
            if (st != IntPtr.Zero)
                sqlite3_finalize(st);
            if (db != IntPtr.Zero)
                sqlite3_close(db);
        }

        return null;
    }

    static string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    static void prepare(string folder)
    {
        Directory.CreateDirectory(folder);
        var q = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -Command \"$ErrorActionPreference='Stop';foreach($n in 'sessions','thread-writer-locks','archived_sessions'){ $src=Join-Path $env:CXMAIN $n; $dst=Join-Path $env:CXEXTRA $n; [IO.Directory]::CreateDirectory($src) | Out-Null; if(Test-Path -LiteralPath $dst){$item=Get-Item -LiteralPath $dst -Force;if($item.LinkType -ne 'Junction' -or $item.Target[0] -ne $src){throw 'Conflict'}}else{New-Item -ItemType Junction -Path $dst -Target $src | Out-Null}}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        q.EnvironmentVariables["CXMAIN"] = home;
        q.EnvironmentVariables["CXEXTRA"] = folder;
        using (var p = Process.Start(q))
        {
            p.WaitForExit();
            if (p.ExitCode != 0)
                throw new IOException(L("共享目录连接失败或存在独立记录，已停止打开，未覆盖原目录。", "Cannot link the shared folders. Existing data was left intact."));
        }
    }

    static string FindPython()
    {
        foreach (string version in new[]
        {
            "314",
            "313",
            "312",
            "311",
            "310"
        }

        )
        {
            foreach (string parent in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Python"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            }

            )
            {
                string exe = Path.Combine(parent, "Python" + version, "python.exe");
                if (File.Exists(exe))
                    return exe;
            }
        }

        throw new FileNotFoundException(L("请安装 Python 3.10 至 3.14，使用默认安装路径。", "Install Python 3.10–3.14 in its default location."));
    }

    static string syncProjects()
    {
        var live = new System.Collections.Generic.List<string>();
        live.Add("0");
        using (var q = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name='ChatGPT.exe'"))
        using (var rs = q.Get())
            foreach (ManagementObject r in rs)
            {
                var cmd = r["CommandLine"] as string;
                if (cmd == null || cmd.Contains("--type="))
                    continue;
                var m = System.Text.RegularExpressions.Regex.Match(cmd, @"CodexProfilesCN\\Profile(\d+)\\Desktop", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (m.Success)
                    live.Add(m.Groups[1].Value);
            }

        string py = FindPython();
        var s = new ProcessStartInfo(py, "-I -X utf8 - " + String.Join(",", live))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using (var p = Process.Start(s))
        {
            using (var stream = typeof(Switcher).Assembly.GetManifestResourceStream("sync.py"))
                stream.CopyTo(p.StandardInput.BaseStream);
            p.StandardInput.Close();
            string result = p.StandardOutput.ReadToEnd().Trim();
            string err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0)
                throw new IOException(L("本轮未完成，将重试。", "Sync failed. Retrying. ") + err.Split('\n').LastOrDefault(x => x.Trim().Length > 0));
            string[] n = result.Split(' ');
            return n[1] == "0" ? L("双向同步 · ", "Two-way sync · ") + n[0] + L(" 个项目    ", " projects    ") + DateTime.Now.ToString("HH:mm:ss") + (n[2] == "0" ? L("  已检查", "  Checked") : L("  已更新 ", "  Updated ") + n[2] + L(" 个配置", " profiles")) : L("有 ", "Conflicts: ") + n[1] + L(" 处冲突，已保留各自版本。请将冲突项改为相同内容。", ". Both versions kept. Resolve each difference in the affected profiles.");
        }
    }

    Timer autoSync = new Timer
    {
        Interval = 5000
    };
    bool working;
    Label info;
    async void syncAll()
    {
        if (working)
            return;
        working = true;
        try
        {
            info.Text = await System.Threading.Tasks.Task.Run(() => syncProjects());
        }
        catch (Exception e)
        {
            info.Text = e.Message;
        }
        finally
        {
            working = false;
        }
    }

    NotifyIcon tray;
    void restoreWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    void setupTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(L("打开管理器", "Show manager"), null, (s, e) => restoreWindow());
        menu.Items.Add(L("立即同步", "Sync now"), null, (s, e) => syncAll());
        menu.Items.Add(L("退出并停止同步", "Quit and stop syncing"), null, (s, e) =>
        {
            tray.Visible = false;
            tray.Dispose();
            Application.Exit();
        });
        tray = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Visible = true,
            Text = L("Codex 双向同步 · 双击打开", "Codex sync · Double-click to open"),
            ContextMenuStrip = menu
        };
        tray.DoubleClick += (s, e) => restoreWindow();
        FormClosing += (s, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };
        autoSync.Tick += (s, e) => syncAll();
        autoSync.Start();
        syncAll();
    }

    static void launch(int i, bool resume = false)
    {
        string id = resume ? latest() : null;
        if (resume && id == null)
            throw new IOException(L("没有找到可接续的本地对话。", "No recent local conversation found."));
        if (i == 0)
        {
            if (id != null)
                Process.Start(new ProcessStartInfo("codex://threads/" + id) { UseShellExecute = true });
            else
                Process.Start("explorer.exe", @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App");
            return;
        }

        if (!File.Exists(app))
            app = locate();
        if (!Path.IsPathRooted(app) || !File.Exists(app))
            throw new IOException(L("找不到客户端。", "Desktop client not found."));
        Directory.CreateDirectory(data(i));
        string folder = Path.Combine(dir(i), "Codex");
        prepare(folder);
        syncProjects();
        string cfg = Path.Combine(folder, "config.toml");
        if (!File.Exists(cfg))
            File.WriteAllText(cfg, "cli_auth_credentials_store = \"file\"\r\n");
        var s = new ProcessStartInfo(app, "--user-data-dir=\"" + data(i) + "\"" + (id == null ? "" : " codex://threads/" + id))
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(app)
        };
        s.EnvironmentVariables["CODEX_HOME"] = folder;
        s.EnvironmentVariables["CODEX_SQLITE_HOME"] = home;
        s.EnvironmentVariables["CODEX_ELECTRON_USER_DATA_PATH"] = data(i);
        s.EnvironmentVariables.Remove("CODEX_THREAD_ID");
        s.EnvironmentVariables.Remove("CODEX_ACCESS_TOKEN");
        s.EnvironmentVariables.Remove("OPENAI_API_KEY");
        Process.Start(s);
    }

    static bool focus(int i)
    {
        foreach (var p in Process.GetProcessesByName("ChatGPT"))
            try
            {
                var h = p.MainWindowHandle;
                if (h == IntPtr.Zero || !p.MainModule.FileName.ToLowerInvariant().Contains(@"\openai.codex_"))
                    continue;
                using (var o = new ManagementObject("Win32_Process.Handle='" + p.Id + "'"))
                {
                    var c = (string)o["CommandLine"];
                    if (c == null)
                        continue;
                    if (profile(c, i + 1) != i)
                        continue;
                    if (IsIconic(h))
                        ShowWindow(h, 9);
                    return SetForegroundWindow(h);
                }
            }
            catch
            {
            }

        return false;
    }

    Timer clock = new Timer
    {
        Interval = 2000
    };
    string[] states;
    static int profile(string c, int n)
    {
        if (String.IsNullOrEmpty(c) || c.Contains("--type=") || c.IndexOf(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) < 0)
            return -1;
        if (!c.Contains("--user-data-dir"))
            return 0;
        for (int i = 1; i < n; i++)
            if (c.IndexOf("--user-data-dir=\"" + data(i) + "\"", StringComparison.OrdinalIgnoreCase) >= 0 || (" " + c + " ").IndexOf(" --user-data-dir=" + data(i) + " ", StringComparison.OrdinalIgnoreCase) >= 0)
                return i;
        return -1;
    }

    static bool target(int k, int selected, bool others)
    {
        return k >= 0 && selected >= 0 && ((k != selected) == others);
    }

    static Process[] family(Process[] parents)
    {
        var tree = parents.ToList();
        using (var q = new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId,Name FROM Win32_Process"))
        using (var rs = q.Get())
        {
            var children = rs.Cast<ManagementObject>().Select(r => new { id = Convert.ToInt32(r["ProcessId"]), parent = Convert.ToInt32(r["ParentProcessId"]), name = ((string)r["Name"]).ToLowerInvariant() }).ToLookup(x => x.parent);
            string[] allowed =
            {
                "chatgpt.exe",
                "codex.exe",
                "codex-computer-use-swift.exe",
                "codex-code-mode-host.exe",
                "node_repl.exe",
                "node.exe",
                "cmd.exe",
                "conhost.exe",
                "uvx.exe",
                "uv.exe",
                "python.exe"
            };
            for (int j = 0; j < tree.Count; j++)
                foreach (var x in children[tree[j].Id])
                {
                    if (!allowed.Contains(x.name) || tree.Any(p => p.Id == x.id))
                        continue;
                    try
                    {
                        var child = Process.GetProcessById(x.id);
                        if (child.StartTime >= tree[j].StartTime && child.Handle != IntPtr.Zero && !child.HasExited)
                        {
                            if (new[]
                            {
                                "node.exe",
                                "python.exe",
                                "cmd.exe",
                                "uv.exe",
                                "uvx.exe"
                            }.Contains(x.name))
                            {
                                using (var info = new ManagementObject("Win32_Process.Handle='" + x.id + "'"))
                                {
                                    var cmd = Convert.ToString(info["CommandLine"]).ToLowerInvariant();
                                    if (!cmd.Contains("mcp") && !cmd.Contains("codex-runtimes") && !cmd.Contains(@"\openai\codex\"))
                                        continue;
                                }
                            }

                            if (x.name == "chatgpt.exe" && parents[0].ProcessName == "ChatGPT")
                            {
                                using (var info = new ManagementObject("Win32_Process.Handle='" + x.id + "'"))
                                    if (!Convert.ToString(info["CommandLine"]).Contains("--type="))
                                        continue;
                            }

                            tree.Add(child);
                        }
                    }
                    catch
                    {
                    }
                }
        }

        return tree.ToArray();
    }

    static int stop(Process[] parents)
    {
        var tree = family(parents);
        foreach (var p in parents)
            try
            {
                if (!p.HasExited)
                    p.CloseMainWindow();
            }
            catch
            {
            }

        var time = Stopwatch.StartNew();
        while (time.ElapsedMilliseconds < 3000 && parents.Any(p => !p.HasExited))
            System.Threading.Thread.Sleep(100);
        foreach (var p in parents)
            try
            {
                if (!p.HasExited)
                    p.Kill();
            }
            catch
            {
            }

        System.Threading.Thread.Sleep(900);
        foreach (var p in tree.Reverse())
            try
            {
                if (!p.HasExited)
                    p.Kill();
            }
            catch
            {
            }

        return tree.Count(p => !p.WaitForExit(500));
    }

    async void closeInstances(bool others, int selected)
    {
        var targets = new System.Collections.Generic.List<Process>();
        var names = new System.Collections.Generic.List<string>();
        using (var q = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='ChatGPT.exe'"))
        using (var rs = q.Get())
            foreach (ManagementObject r in rs)
            {
                int k = profile(r["CommandLine"] as string, items.Count);
                if (!target(k, selected, others))
                    continue;
                try
                {
                    var p = Process.GetProcessById(Convert.ToInt32(r["ProcessId"]));
                    if (p.MainModule.FileName.IndexOf(@"\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) < 0 || p.Handle == IntPtr.Zero || p.HasExited)
                        continue;
                    targets.Add(p);
                    names.Add((k + 1) + " · " + label(k));
                }
                catch (ArgumentException)
                {
                }
            }

        if (targets.Count == 0)
        {
            status.Text = L("没有符合条件的运行实例。", "No matching instances are running.");
            return;
        }

        if (MessageBox.Show(this, L("将关闭以下实例及其后台服务：\n", "Close these instances and their background services?\n") + String.Join("\n", names) + L("\n\n未退出的进程会被强制结束，正在执行的任务可能中断。请先保存工作。登录文件会保留。", "\n\nRemaining processes will be stopped forcibly. Save your work first. Sign-in files will be kept."), L("确认关闭实例", "Close instances"), MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
            return;
        clock.Stop();
        Enabled = false;
        status.Text = L("正在关闭实例并清理后台进程…", "Closing instances and background services…");
        try
        {
            int left = await System.Threading.Tasks.Task.Run(() => stop(targets.ToArray()));
            scan();
            status.Text = left > 0 ? L("仍有 ", "Still running: ") + left + L(" 个进程未退出，请检查。", " processes. Please check.") : L("已关闭 ", "Closed ") + targets.Count + L(" 个实例，未清除登录数据。", " instances. Sign-in data retained.");
        }
        catch (Exception e)
        {
            MessageBox.Show(e.Message);
        }
        finally
        {
            Enabled = true;
            clock.Start();
        }
    }

    void scan()
    {
        var a = Enumerable.Repeat(L("未运行", "Offline"), items.Count).ToArray();
        try
        {
            using (var q = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='ChatGPT.exe'"))
            using (var results = q.Get())
                foreach (ManagementObject r in results)
                {
                    int k = profile(r["CommandLine"] as string, a.Length);
                    if (k < 0)
                        continue;
                    if (k >= a.Length)
                        continue;
                    try
                    {
                        using (var p = Process.GetProcessById(Convert.ToInt32(r["ProcessId"])))
                            a[k] = p.MainWindowHandle == IntPtr.Zero ? L("后台运行", "In tray") : L("运行中", "Running");
                    }
                    catch (ArgumentException)
                    {
                    }
                }
        }
        catch
        {
            a = Enumerable.Repeat(L("未知", "Unknown"), a.Length).ToArray();
        }

        states = a;
        for (int i = 0; i < a.Length; i++)
        {
            var r = items[i];
            r.state.Text = "●  " + a[i];
            r.state.ForeColor = a[i] == L("运行中", "Running") ? green : a[i] == L("后台运行", "In tray") ? Color.DarkGoldenrod : Color.SlateGray;
            r.open.Text = a[i] == L("运行中", "Running") ? L("切换", "Switch") : L("打开", "Open");
            r.close.Enabled = a[i] == L("运行中", "Running") || a[i] == L("后台运行", "In tray");
            r.other.Enabled = a.Where((v, j) => j != i).Any(v => v == L("运行中", "Running") || v == L("后台运行", "In tray"));
        }
    }

    class Row
    {
        public Label state, title;
        public Button open, close, other;
    }

    System.Collections.Generic.List<Row> items = new System.Collections.Generic.List<Row>();
    Color green = Color.FromArgb(12, 112, 94);
    Panel panel = new Panel();
    Label status;
    string label(int i)
    {
        var f = Path.Combine(dir(i), "name.txt");
        return File.Exists(f) ? File.ReadAllText(f) : (i == 0 ? L("原有账号", "Default account") : L("账号 ", "Account ") + (i + 1));
    }

    Label txt(Control p, string t, int x, int y, int w, int h)
    {
        var l = new Label
        {
            Bounds = new Rectangle(x, y, w, h),
            Text = t,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft
        };
        p.Controls.Add(l);
        return l;
    }

    Button btn(Control p, string t, int x, int y, int w, Action a, bool main = false)
    {
        var b = new Button
        {
            Text = t,
            Bounds = new Rectangle(x, y, w, 34),
            FlatStyle = FlatStyle.Flat,
            BackColor = main ? green : Color.White,
            ForeColor = main ? Color.White : ForeColor,
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderColor = main ? green : Color.FromArgb(218, 225, 229);
        b.Click += (s, e) => a();
        p.Controls.Add(b);
        return b;
    }

    void edit(int i)
    {
        using (var d = new Form
        {
            Text = i == items.Count ? L("添加账号", "Add account") : L("修改备注", "Edit label"),
            Font = Font,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(340, 120),
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        }

        )
        {
            var box = new TextBox
            {
                Bounds = new Rectangle(18, 18, 304, 30),
                Text = label(i),
                MaxLength = 32
            };
            d.Controls.Add(box);
            d.CancelButton = btn(d, L("取消", "Cancel"), 140, 65, 86, () => d.Close());
            d.AcceptButton = btn(d, L("保存", "Save"), 236, 65, 86, () =>
            {
                if (box.Text.Trim().Length > 0)
                    d.DialogResult = DialogResult.OK;
            }, true);
            if (d.ShowDialog(this) != DialogResult.OK)
                return;
            Directory.CreateDirectory(dir(i));
            File.WriteAllText(Path.Combine(dir(i), "name.txt"), box.Text.Trim());
            if (i == items.Count)
            {
                panel.AutoScrollPosition = Point.Empty;
                addRow(i);
                panel.ScrollControlIntoView(items[i].title.Parent);
                status.Text = L("已添加账号，点击「打开」后登录。", "Account added. Click Open to sign in.");
            }
            else
            {
                items[i].title.Text = label(i);
                status.Text = L("备注已保存。", "Label saved.");
            }

            scan();
        }
    }

    void addRow(int i)
    {
        var p = new Panel
        {
            Bounds = new Rectangle(0, i * 62, 686, 58),
            BackColor = Color.White
        };
        panel.Controls.Add(p);
        var r = new Row();
        items.Add(r);
        r.title = txt(p, label(i), 14, 0, 140, 58);
        r.title.Font = new Font(Font, FontStyle.Bold);
        r.state = txt(p, "", 157, 0, 100, 58);
        r.open = btn(p, L("打开", "Open"), 255, 12, 73, () =>
        {
            if (!focus(i))
                launch(i);
            status.Text = L("已请求打开 ", "Opening ") + label(i);
        }, true);
        r.close = btn(p, L("关闭", "Close"), 334, 12, 65, () => closeInstances(false, i));
        r.other = btn(p, L("关闭其他", "Close others"), 405, 12, 107, () => closeInstances(true, i));
        btn(p, L("接续", "Resume"), 518, 12, 83, () =>
        {
            launch(i, true);
            status.Text = L("已请求接续最近更新的会话。若未跳转，请从历史列表打开。", "Opening the latest chat. If it does not appear, select it from history.");
        });
        btn(p, L("备注", "Label"), 609, 12, 64, () => edit(i));
    }

    Switcher()
    {
        BuildView();
        Shown += (s, e) =>
        {
            scan();
            clock.Start();
            setupTray();
        };
        clock.Tick += (s, e) => scan();
    }

    void BuildView()
    {
        Text = L("Codex 账号管理器", "Codex account manager");
        Font = new Font(english ? "Segoe UI" : "Microsoft YaHei UI", english ? 9.5f : 10f);
        ForeColor = Color.FromArgb(35, 49, 61);
        BackColor = Color.FromArgb(243, 246, 248);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        int n = 1;
        while (Directory.Exists(dir(n)))
            n++;
        int h = Math.Min(7, Math.Max(3, n)) * 62;
        ClientSize = new Size(744, h + 156);
        txt(this, L("Codex · 多实例共享", "Codex Switcher"), 20, 10, 300, 46).Font = new Font(Font.FontFamily, 16, FontStyle.Bold);
        btn(this, english ? "中文" : "English", 350, 16, 102, ChangeLanguage);
        btn(this, L("立即同步", "Sync now"), 465, 16, 114, syncAll);
        btn(this, L("＋ 添加账号", "+ Add account"), 587, 16, 121, () => edit(items.Count), true);
        panel.SetBounds(20, 66, 710, h);
        panel.AutoScroll = true;
        Controls.Add(panel);
        for (int j = 0; j < n; j++)
            addRow(j);
        status = txt(this, L("每 5 秒检查一次。关闭窗口后在托盘运行。请勿同时发送同一对话。", "Checks every 5s. Close to tray. Avoid sending to one chat from two windows."), 21, h + 104, 690, 36);
        status.ForeColor = Color.SlateGray;
        info = txt(this, L("正在检查项目…", "Checking projects…"), 21, h + 68, 690, 34);
        info.ForeColor = green;
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.ThreadException += (s, e) => MessageBox.Show(e.Exception.Message);
        if (File.Exists(Path.Combine(root, "pending.slot")) || File.Exists(Path.Combine(root, "active.slot")) && File.ReadAllText(Path.Combine(root, "active.slot")).Trim() != "0")
        {
            MessageBox.Show(L("请先通过单实例版切回原账号。", "Switch back to the original account in the single-instance version first."));
            return;
        }

        string consent = Path.Combine(root, "sharing-consent-v1");
        if (!File.Exists(consent))
        {
            if (MessageBox.Show(L("此非官方工具会让本机多个账号共用 Codex 会话目录和 SQLite 存储，并双向修改本地项目分组。各账号可能看到其他账号的对话和文件路径。请只用于自己有权共享的账号，并先备份 .codex。不要在两个窗口同时编辑同一对话。\n\n是否启用共享？", "This unofficial tool shares Codex session folders and SQLite storage across local accounts and syncs project groups both ways. Other accounts may see chats and file paths. Only use accounts you may share data between. Back up .codex first. Do not edit a chat from two windows at once.\n\nEnable sharing?"), L("首次启动 · 数据共享说明", "First run · Data sharing"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            try
            {
                FindPython();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
                return;
            }

            Directory.CreateDirectory(root);
            File.WriteAllText(consent, "1");
        }

        using (var w = new Switcher())
        {
            bool first;
            using (var guard = new System.Threading.Mutex(true, "Local\\CodexMultiSyncCN", out first))
            {
                using (var ev = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\CodexMultiSyncShowCN"))
                {
                    if (first)
                    {
                        var timer = new Timer
                        {
                            Interval = 350
                        };
                        timer.Tick += (sender, args2) =>
                        {
                            if (ev.WaitOne(0))
                                w.restoreWindow();
                        };
                        timer.Start();
                        Application.Run(w);
                    }
                    else
                        ev.Set();
                }
            }
        }
    }
}
