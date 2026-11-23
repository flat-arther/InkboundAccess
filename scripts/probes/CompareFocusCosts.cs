using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.UI;
using InkboundAccess.Diagnostics;
public static class InkboundQuery {
 public static bool Skip() { return false; }
 public static object Run() {
  const BindingFlags F=BindingFlags.Static|BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var manager=UIManager.Instance;
  var original=manager.FocusedWidget;
  var targets=manager.WidgetsById.Values.Where(w=>w.Id.StartsWith("stats:stat:")&&!w.IsHidden()).Take(2).ToArray();
  if(targets.Length!=2)throw new Exception("Open stats first.");
  var ht=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");
  var harmony=Activator.CreateInstance(ht,"InkboundAccess.Diagnostics.CompareFocusCosts");
  var descriptor=ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
  var patch=ht.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5);
  var rows=new List<object>();
  try {
   for(int phase=0;phase<3;phase++) {
    if(phase==1)patch.Invoke(harmony,new object[]{typeof(InkboundAccess.Buffers.BufferCollection).GetMethod("AutoSelect"),Activator.CreateInstance(descriptor,typeof(InkboundQuery).GetMethod("Skip")),null,null,null});
    if(phase==2)ht.GetMethod("UnpatchSelf").Invoke(harmony,null);
    var times=new List<double>(); int gc=GC.CollectionCount(0);
    for(int i=0;i<10;i++) { var w=Stopwatch.StartNew(); manager.SetFocus(targets[i%2],announce:false); times.Add(w.Elapsed.TotalMilliseconds); }
    rows.Add(DevContext.Object("phase",phase==1?"automatic-buffer-selection-bypassed":"normal","meanMs",times.Average(),"maxMs",times.Max(),"gc0",GC.CollectionCount(0)-gc));
   }
   return rows;
  } finally { ht.GetMethod("UnpatchSelf").Invoke(harmony,null); manager.SetFocus(original,announce:false); }
 }
}
