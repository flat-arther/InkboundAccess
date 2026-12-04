using System;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using static InkboundAccess.Diagnostics.DevContext;

// Real read-only scanner reads; temporarily moves only the inspection-position field
// within this callback and restores it before Unity resumes. No world commands or speech.
public static class InkboundQuery
{
    private const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    private static int Collections, Checks, EmptyResolves;
    private static bool Watching;
    public static bool Collect() { if(Watching)Collections++;return true; }
    public static bool Empty() { EmptyResolves++;return false; }
    private static void Check(bool condition,string message) { if(!condition)throw new Exception(message);Checks++; }
    public static object Run()
    {
        if(App.Targeting.IsTargeting)throw new Exception("Cancel targeting before this fixture.");
        var mod=typeof(DevContext).Assembly;
        var sources=mod.GetType("InkboundAccess.Buffers.GameBufferSources");
        var nav=mod.GetType("InkboundAccess.Exploration.NavigationCursor");
        var read=sources.GetMethod("NavigationSubject",Static);
        var begin=sources.GetMethod("BeginRead",Static);
        if(begin==null)throw new Exception("Install the scoped-read build first.");
        var position=nav.GetProperty("Position",Static);
        var originalPosition=position.GetValue(null);
        var originalFocus=InkboundAccess.UI.UIManager.Instance.FocusedWidget;
        var ht=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");
        var harmony=Activator.CreateInstance(ht,"InkboundAccess.Diagnostics.VerifyScopedBufferReads");
        var hm=ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
        var patch=ht.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5);
        Action<MethodInfo,string> prefix=(target,name)=>patch.Invoke(harmony,new object[]{target,Activator.CreateInstance(hm,typeof(InkboundQuery).GetMethod(name)),null,null,null});
        Func<IDisposable> scope=()=> (IDisposable)begin.Invoke(null,null);
        Func<object> subject=()=>read.Invoke(null,null);
        try
        {
            nav.GetMethod("Hit",Static).Invoke(null,null); // Warm the existing hit-object cache in this frame.
            prefix(mod.GetType("InkboundAccess.Exploration.WorldModel").GetMethod("Collect",Static),"Collect");
            Watching=true;
            Collections=0;subject();subject();
            Check(Collections==2,"Independent unscoped reads stay fresh");
            Collections=0;object first;
            using(scope()) { first=subject();Check(ReferenceEquals(first,subject()),"Equivalent scoped reads share copied facts");Check(Collections==1,"One world collection within a scoped read"); }
            Collections=0;
            using(scope()) { var next=subject();Check(Collections==1,"The next operation recollects");Check(first==null||!ReferenceEquals(first,next),"No previous-operation object is retained"); }
            Collections=0;
            using(scope()) { var outer=subject();using(scope())Check(ReferenceEquals(outer,subject()),"Nested reads share the owner");Check(ReferenceEquals(outer,subject())&&Collections==1,"Nested disposal keeps its owner active"); }
            Collections=0;
            try { using(scope()){subject();throw new InvalidOperationException("fixture");} }catch(InvalidOperationException){}
            subject();Check(Collections==2,"Exceptional disposal does not leak cached facts");
            Collections=0;
            using(scope()) {
                subject();var p=(FixedPointy.FixVec2)originalPosition;
                position.GetSetMethod(true).Invoke(null,new object[]{new FixedPointy.FixVec2(p.X+FixedPointy.Fix.One,p.Y)});
                subject();Check(Collections==2,"A changed inspection position invalidates the scoped subject");
                position.GetSetMethod(true).Invoke(null,new[]{originalPosition});subject();
                Check(Collections==3,"Returning to the prior position still resolves current facts");
            }
            prefix(sources.GetMethod("ResolveNavigationSubject",Static),"Empty");
            EmptyResolves=0;
            using(scope()){Check(subject()==null&&subject()==null,"Absent navigation subject remains absent");Check(EmptyResolves==1,"Absent subjects are also shared within the operation");}
            Check(InkboundAccess.UI.UIManager.Instance.FocusedWidget==originalFocus,"Reads preserve accessible focus");
            return Object("passed",Checks,"worldCommands",0,"speech",0);
        }
        finally
        {
            Watching=false;position.GetSetMethod(true).Invoke(null,new[]{originalPosition});
            ht.GetMethod("UnpatchSelf").Invoke(harmony,null);
        }
    }
}
