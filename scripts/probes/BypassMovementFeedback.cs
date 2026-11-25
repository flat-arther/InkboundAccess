using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
public static class InkboundQuery {
 public static object Run() {
  var prior=AppDomain.CurrentDomain.GetAssemblies().Where(a=>a!=typeof(InkboundQuery).Assembly).Select(a=>a.GetType("MovementFeedbackBypass")).FirstOrDefault(t=>t!=null);
  if(prior!=null)return prior.GetMethod("Toggle").Invoke(null,null);
  return MovementFeedbackBypass.Toggle();
 }
}
public static class MovementFeedbackBypass {
 private static object Harmony;
 private static bool Enabled;
 private static readonly HashSet<string> Skipped=new HashSet<string>{"startup-announcement","character-zones","binding-preview","incoming-threats","threat-warnings","review-buffers","sonar","walltones","hazard-audio"};
 public static bool Before(string name) => !Skipped.Contains(name);
 public static object Toggle() {
  const BindingFlags F=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  var mod=typeof(DevContext).Assembly;
  if(!(bool)mod.GetType("InkboundAccess.Diagnostics.DebugTestMute").GetField("Muted",F).GetValue(null))throw new Exception("Requires a muted diagnostic session.");
  if(Enabled){Harmony.GetType().GetMethod("UnpatchSelf").Invoke(Harmony,null);Enabled=false;return "Normal feedback callbacks restored.";}
  var ht=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="0Harmony").GetType("HarmonyLib.Harmony");
  Harmony=Activator.CreateInstance(ht,"InkboundAccess.Diagnostics.MovementFeedbackBypass");
  var descriptor=ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
  ht.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5).Invoke(Harmony,new object[]{mod.GetType("InkboundAccess.Ticker").GetMethod("Run",F),Activator.CreateInstance(descriptor,typeof(MovementFeedbackBypass).GetMethod("Before")),null,null,null});
  Enabled=true;return "Temporarily bypassing selected feedback callbacks; native movement and combat simulation remain active.";
 }
}
