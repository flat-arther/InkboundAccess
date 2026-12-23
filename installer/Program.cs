using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Setup;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var mutex = new Mutex(true,@"Local\InkboundAccessSetup",out bool first);
        if (!first) { MessageBox.Show(Texts.Get("already")); return; }
        Application.Run(new MainForm());
    }
}

static class Texts
{
    public static string Locale(CultureInfo culture) => culture.TwoLetterISOLanguageName switch {
        "de" => "de-DE", "fr" => "fr-FR", "ja" => "ja-JP", "zh" => "zh-CN", _ => "en-US"
    };
    public static Dictionary<string,string> Load(string locale)
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream($"Setup.locale.{locale}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
    }
    static readonly Dictionary<string,string> Strings = Load(Locale(CultureInfo.CurrentUICulture));
    public static string Get(string key, params object[] args) => string.Format(Strings[key],args);
}

sealed class MainForm : Form
{
    readonly TextBox folder = new() { Dock=DockStyle.Fill };
    readonly TextBox status = Output();
    readonly TextBox notes = Output();
    readonly Button browse = ActionButton("browse"), install = ActionButton("install"),
        uninstall = ActionButton("uninstall"), patreon = ActionButton("patreon"), close = ActionButton("close");
    List<Release>? releases;
    bool busy;
    string PathText => folder.Text.Trim().Trim('"');
    string Latest => Releases.TestTag.Length > 0 || releases is not {Count:>0} ? Releases.BundledVersion : releases[0].Tag[1..];
    static TextBox Output() => new() { Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
        Dock=DockStyle.Fill,BackColor=SystemColors.Window,TabStop=true };
    static Button ActionButton(string key) => new() { Text=Texts.Get(key),AutoSize=true,Padding=new Padding(8,3,8,3) };

    public MainForm()
    {
        Text = Texts.Get("title") + (Releases.TestTag.Length > 0 ? " — " + Releases.TestTag : "");
        AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(780,530);
        MinimumSize=new Size(640,440);
        StartPosition=FormStartPosition.CenterScreen;
        var grid = new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=2,RowCount=7 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i=0;i<7;i++) grid.RowStyles.Add(i switch {
            3 => new RowStyle(SizeType.Absolute,92), 5 => new RowStyle(SizeType.Percent,100), _ => new RowStyle(SizeType.AutoSize)
        });
        void AddField(string key,TextBox box,int row)
        {
            var label = new Label { Text=Texts.Get(key),AutoSize=true,Margin=new Padding(3,8,3,4),TabIndex=row*2 };
            box.AccessibleName=label.Text.Replace("&","");
            box.TabIndex=row*2+1;
            grid.Controls.Add(label,0,row);
            grid.Controls.Add(box,0,row+1);
            if (row!=0) grid.SetColumnSpan(box,2);
        }
        AddField("folder",folder,0);
        browse.TabIndex=2;
        grid.Controls.Add(browse,1,1);
        AddField("status",status,2);
        AddField("notes",notes,4);
        var buttons = new FlowLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,TabIndex=11,Padding=new Padding(0,8,0,0) };
        buttons.Controls.AddRange([install,uninstall,patreon,close]);
        grid.Controls.Add(buttons,0,6);
        grid.SetColumnSpan(buttons,2);
        Controls.Add(grid);
        CancelButton=close;
        close.Click+=(_,_)=>Close();
        FormClosing+=(_,e)=>e.Cancel=busy;
        browse.Click+=(_,_)=>{
            using var picker = new FolderBrowserDialog { InitialDirectory=PathText,ShowNewFolderButton=false,
                Description=folder.AccessibleName!,UseDescriptionForTitle=true };
            if (picker.ShowDialog(this)==DialogResult.OK) folder.Text=picker.SelectedPath;
        };
        patreon.Click+=(_,_)=>{
            try { Process.Start(new ProcessStartInfo("https://patreon.com/flatarther"){UseShellExecute=true}); }
            catch { ShowStatus(Texts.Get("browser")); }
        };
        install.Click+=async (_,_)=>await Run(false);
        uninstall.Click+=async (_,_)=>await Run(true);
        folder.TextChanged+=(_,_)=>RefreshState();
        Shown+=async (_,_)=>{
            try { folder.Text=Steam.Detect(); } catch { folder.Clear(); }
            RefreshState();
            try { releases=await Releases.Fetch(); } catch { releases=[]; }
            if (!IsDisposed && !busy) RefreshState();
        };
    }

    void ShowStatus(string message)
    {
        status.Text=message;
        if (IsHandleCreated) status.AccessibilityObject.RaiseAutomationNotification(
            System.Windows.Forms.Automation.AutomationNotificationKind.Other,
            System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,message);
    }

    void RefreshState(string? result=null)
    {
        install.Enabled=uninstall.Enabled=false;
        notes.Clear();
        try
        {
            var target = new Installation(PathText);
            bool valid = Installation.Valid(PathText);
            bool recover = valid && target.Interrupted;
            var old = valid && !recover ? target.Installed : null;
            var version = old == null ? null : Version.Parse(old.Version);
            bool online = releases is {Count:>0};
            bool ready = online || Releases.OfflineAvailable;
            var lines = new List<string>();
            if (result != null) lines.Add(result);
            if (!valid) lines.Add(Texts.Get("invalid"));
            else if (recover) lines.Add(Texts.Get("interrupted"));
            else if (old != null) lines.Add(Texts.Get("installed",old.Version));
            else lines.Add(Texts.Get(target.Unmanaged ? "unmanaged" : "absent"));
            if (ready) lines.Add(Texts.Get("available",Latest));
            if (!online) lines.Add(Texts.Get(releases==null ? "checking" : "offline"));
            if (valid && Installation.Running) lines.Add(Texts.Get("running"));
            install.Text=Texts.Get(recover ? "recover" : old==null ? "install" :
                version < Version.Parse(Latest) ? "update" : "repair");
            install.Enabled=valid && (recover || (releases!=null && ready && (version==null || version<=Version.Parse(Latest))));
            uninstall.Enabled=old!=null;
            notes.Text=string.Join("\r\n\r\n",(releases ?? []).Where(r => version==null ||
                r.Prerelease || Version.Parse(r.Tag[1..])>version).Select(r => r.Tag+"\r\n"+r.Body)).ReplaceLineEndings("\r\n");
            if (notes.Text.Length==0) notes.Text=Texts.Get(online ? "current" : "noNotes");
            ShowStatus(string.Join("\r\n",lines));
        }
        catch { ShowStatus(Texts.Get("error")); }
    }

    internal static TaskDialogPage UninstallPrompt(string title) => new()
    {
        Caption = title,
        Heading = Texts.Get("confirm"),
        Verification = new TaskDialogVerificationCheckBox(Texts.Get("removeSettings")),
        Buttons = { new TaskDialogButton(Texts.Get("uninstall")), TaskDialogButton.Cancel },
        DefaultButton = TaskDialogButton.Cancel,
        AllowCancel = true
    };

    async Task Run(bool remove)
    {
        if (busy) return;
        if (Installation.Running) { ShowStatus(Texts.Get("running")); return; }
        var target=new Installation(PathText);
        bool removeSettings = false;
        if (remove)
        {
            var prompt = UninstallPrompt(Text);
            if (TaskDialog.ShowDialog(this,prompt) != prompt.Buttons[0]) return;
            removeSettings = prompt.Verification!.Checked;
        }
        busy=true;
        status.Focus();
        folder.Enabled=browse.Enabled=install.Enabled=uninstall.Enabled=close.Enabled=false;
        string message;
        try
        {
            if (target.Interrupted)
            {
                await Task.Run(target.Recover);
                message="recovered";
            }
            else
            {
                ShowStatus(Texts.Get(remove ? "removing" : "preparing"));
                var bytes=remove ? null : await Releases.Download(releases?.FirstOrDefault(),Latest);
                if (!remove) ShowStatus(Texts.Get("installing"));
                await Task.Run(()=>target.Apply(bytes,Releases.TestTag,Latest,removeSettings));
                message=removeSettings ? "removedSettings" : remove ? "removed" : "done";
            }
        }
        catch (RuntimeConflict) { message="conflict"; }
        catch (UnauthorizedAccessException) { message="denied"; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { message="network"; }
        catch { message="error"; }
        busy=false;
        folder.Enabled=browse.Enabled=close.Enabled=true;
        RefreshState(Texts.Get(message));
    }
}
