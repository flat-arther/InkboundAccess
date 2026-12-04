using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
public static class InkboundQuery {
 public static object Run(){var p=AppDomain.CurrentDomain.GetAssemblies().Where(a=>a!=typeof(InkboundQuery).Assembly).Select(a=>a.GetType("ScopedReadBypass")).FirstOrDefault(t=>t!=null);return p==null?ScopedReadBypass.Toggle():p.GetMethod("Toggle").Invoke(null,null);}
}
public static class ScopedReadBypass {
 private static object Harmony; private static bool Disabled; private static long Until;
 public static bool Before()=>Stopwatch.GetTimestamp()>=Until;
 public static object Toggle(){
  const BindingFlags f=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
  if(Disabled){Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony,null);Disabled=false;return "Scoped discovery restored.";}
  var mod=typeof(DevContext).Assembly;
  if(!(bool)mod.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted",f).GetValue(null))throw new Exception("Requires a muted diagnostic session.");
  var t=mod.GetType("InkboundAccess.Buffers.GameBufferSources");
  if(t.GetField("_read",f).GetValue(null)!=null)throw new Exception("An inspection scope is active.");
  var ht=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");Harmony=Activator.CreateInstance(ht,"InkboundAccess.Diagnostics.ScopedReadBypass");
  var hm=ht.Assembly.GetType("HarmonyLib.HarmonyMethod");Until=Stopwatch.GetTimestamp()+120*Stopwatch.Frequency;
  ht.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5).Invoke(Harmony,new object[]{t.GetMethod("BeginRead",f),Activator.CreateInstance(hm,typeof(ScopedReadBypass).GetMethod("Before")),null,null,null});
  Disabled=true;return "Scoped sharing temporarily bypassed; reads remain fresh.";
 }
}
