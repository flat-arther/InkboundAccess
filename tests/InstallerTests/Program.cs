using Setup;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

static void Check(bool ok,string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
var english=Texts.Load("en-US");
foreach (string code in new[]{"en-US","fr-FR","de-DE","ja-JP","zh-CN"})
{
    var table=Texts.Load(code);
    Check(table.Count==english.Count && english.All(p=> !string.IsNullOrWhiteSpace(table[p.Key]) &&
        Regex.Matches(p.Value,@"\{\d+\}").Select(m=>m.Value).SequenceEqual(
        Regex.Matches(table[p.Key],@"\{\d+\}").Select(m=>m.Value))),code);
    var keys=table.Where(p=>p.Key is not ("repair" or "recover" or "update") && p.Value.Contains('&'))
        .Select(p=>char.ToUpperInvariant(p.Value.Split('&')[1][0])).ToArray();
    Check(keys.Length==8 && keys.Distinct().Count()==8,code+" access keys");
}
Check(Texts.Locale(new("fr-CA"))=="fr-FR" && Texts.Locale(new("es-ES"))=="en-US","locale fallback");
// Exercise the real WinForms controls without showing a window or moving desktop focus.
WindowsFormsSynchronizationContext.AutoInstall = false;
using (var form = new MainForm())
{
    var prompt = MainForm.UninstallPrompt(form.Text);
    Check(prompt.Verification is {Checked:false} && prompt.AllowCancel && prompt.Buttons.Count==2 &&
        prompt.DefaultButton==prompt.Buttons[1],"uninstall starts unchecked and defaults to Cancel");
    prompt.Verification!.Checked = true;
    Check(!MainForm.UninstallPrompt(form.Text).Verification!.Checked,"uninstall choice resets after cancellation");
    var grid = (TableLayoutPanel)form.Controls[0];
    var controls = grid.Controls.Cast<Control>().OrderBy(c=>c.TabIndex)
        .SelectMany(c=>c is FlowLayoutPanel panel ? panel.Controls.Cast<Control>() : new[]{c})
        .Where(c=>c.TabStop).ToArray();
    Check(controls.Length==8 && controls[0] is TextBox {ReadOnly:false} && controls[1] is Button &&
        controls[2] is TextBox {ReadOnly:true,Multiline:true} && controls[3] is TextBox {ReadOnly:true,Multiline:true} &&
        controls.Skip(4).All(c=>c is Button) && controls[7]==form.CancelButton,"installer tab order and accessible readouts");
}
var zip=File.ReadAllBytes(args[0]);
var (manifest,data)=Installation.Open(zip);
var tag=args[1]=="stable" ? "" : args[1];
Check(manifest.TestTag==tag && manifest.Commit==args[2] && manifest.Version==args[3],"release identity");
if (args.Contains("--live"))
{
    var releases=await Releases.Fetch();
    Check(releases[0].Tag==tag && releases[0].Prerelease,"public prerelease");
    var downloaded=await Releases.Download(releases[0],args[3]); Check(zip.SequenceEqual(downloaded),"public download and GitHub digest");
    Check(Installation.Valid(Steam.Detect()),"local Steam detection");
}
const string mod=Installation.Plugin;
Check(new[]{"InkboundAccess.Host.dll","InkboundAccess.dll","prism.dll","Loadstar.Net.dll","loadstar.dll","native/NOTICE",
    "native/LICENSES/loadstar.txt","native/LICENSES/prism/mpl-2.0.txt"}.All(n=>data.ContainsKey(mod+n)),"mod dependencies");
Check(!data.Keys.Any(n=>Regex.IsMatch(n,@"(Assembly-CSharp|UnityEngine|Microsoft\.CodeAnalysis|InkboundModEnabler\.dll|\.pdb$)",RegexOptions.IgnoreCase)),"no game or developer binaries");
foreach (var name in Directory.GetFiles("assets","*",SearchOption.AllDirectories))
    if (!data.ContainsKey(mod+name.Replace('\\','/'))) throw new Exception(name);
var temp=Directory.CreateTempSubdirectory();
try
{
    var library=Path.Combine(temp.FullName,"Other Library");
    var game=Path.Combine(library,"steamapps","common","Inkbound");
    string PathIn(string name)=>Path.Combine(game,name);
    void Put(string name,string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn(name))!);
        File.WriteAllText(PathIn(name),text);
    }
    Put("Inkbound.exe","");
    Put("Inkbound_Data/Managed/Assembly-CSharp.dll","");
    Put("../../appmanifest_1062810.acf","\"installdir\" \"Inkbound\"");
    Directory.CreateDirectory(Path.Combine(temp.FullName,"steamapps"));
    File.WriteAllText(Path.Combine(temp.FullName,"steamapps/libraryfolders.vdf"),"\"path\" \""+library.Replace("\\","\\\\")+"\"");
    Check(Steam.Find(temp.FullName)==game,"secondary Steam library");
    bool running = true;
    var target=new Installation(game, () => running);
    try { target.Apply(zip,tag); throw new Exception("running game was modified"); } catch(IOException) {}
    Check(target.Installed==null,"running game blocks changes");
    running = false;
    string[] settings = ["BepInEx/config/inkbound.access.cfg","BepInEx/config/inkbound.access.cfg.bak",
        "BepInEx/config/InkboundAccess/InputBindings.json","BepInEx/config/InkboundAccess/InputBindings.json.bak"];
    foreach (var name in settings) Put(name,"custom");
    string[] unrelated = ["BepInEx/config/Other.cfg","BepInEx/config/InkboundAccess/tutorial-profiles/test/save.json",
        "BepInEx/config/InkboundAccess/InputBindings.json.extra","save-game/save.json"];
    foreach (var name in unrelated) Put(name,"keep");
    target.Apply(zip,tag);
    Check(target.Installed?.Version==args[3] && File.ReadAllText(PathIn("doorstop_config.ini")).Contains(@"BepInEx\UnstrippedLibs"),"fresh install");
    var old=target.Installed!;
    Put(mod+"retired.txt","old");
    old.Files.Add(mod+"retired.txt",Installation.Hash("old"u8.ToArray()));
    Put(mod+"installed.json",JsonSerializer.Serialize(old with {Version="0.0.1"}));
    Put(mod+"prism.dll","bad");
    target.Apply(zip,tag);
    Check(!File.Exists(PathIn(mod+"retired.txt")) && File.ReadAllBytes(PathIn(mod+"prism.dll")).SequenceEqual(data[mod+"prism.dll"]),"upgrade and repair");
    Put(".inkbound-access-transaction",JsonSerializer.Serialize(new Dictionary<string,byte[]> { [mod+"prism.dll"]=data[mod+"prism.dll"] }));
    Put(mod+"prism.dll","partial");
    target.Recover();
    Check(!target.Interrupted && File.ReadAllBytes(PathIn(mod+"prism.dll")).SequenceEqual(data[mod+"prism.dll"]),"interrupted recovery");
    Put(mod+"InkboundAccess.Host.dll","before");
    Put(mod+"prism.dll","locked");
    using (File.Open(PathIn(mod+"prism.dll"),FileMode.Open,FileAccess.Read,FileShare.Read))
    {
        try { target.Apply(zip,tag); throw new Exception("locked file replaced"); } catch(Exception e) when (e is IOException or UnauthorizedAccessException) {}
    }
    Check(!target.Interrupted && File.ReadAllText(PathIn(mod+"InkboundAccess.Host.dll"))=="before","failed repair rolls back");
    target.Apply(zip,tag);
    target.Apply(null);
    Check(!File.Exists(PathIn("winhttp.dll")) && !File.Exists(PathIn(mod+"InkboundAccess.dll")) &&
        settings.All(n=>File.ReadAllText(PathIn(n))=="custom"),"uninstall preserves settings and backups by default");
    Put("doorstop_config.ini","enabled=false\ntarget_assembly=old\ndll_search_path_override=\ncustom=true");
    string original=File.ReadAllText(PathIn("doorstop_config.ini"));
    target.Apply(zip,tag);
    using (File.Open(PathIn(settings[^1]),FileMode.Open,FileAccess.Read,FileShare.Read))
    {
        try { target.Apply(null,removeSettings:true); throw new Exception("locked backup deleted"); }
        catch(Exception e) when (e is IOException or UnauthorizedAccessException) {}
    }
    Check(target.Installed!=null && !target.Interrupted && settings.All(n=>File.ReadAllText(PathIn(n))=="custom"),
        "failed uninstall restores settings and receipt");
    target.Apply(null,removeSettings:true);
    Check(settings.All(n=>!File.Exists(PathIn(n))) && unrelated.All(n=>File.ReadAllText(PathIn(n))=="keep"),
        "opt-in reset removes only mod preferences, bindings and backups");
    Check(File.ReadAllText(PathIn("doorstop_config.ini"))==original,"Doorstop restoration");
    Put("winhttp.dll","foreign");
    try { target.Apply(zip,tag); throw new Exception("foreign runtime overwritten"); } catch(RuntimeConflict) {}
    Check(File.ReadAllText(PathIn("winhttp.dll"))=="foreign" && target.Installed==null,"runtime conflict");
    File.Delete(PathIn("winhttp.dll"));
    target.Apply(zip,tag);
    Put("BepInEx/plugins/Other/Other.dll","user");
    target.Apply(null);
    Check(File.Exists(PathIn("winhttp.dll")) && File.Exists(PathIn("BepInEx/plugins/Other/Other.dll")),"shared runtime retained");
}
finally { temp.Delete(true); }
