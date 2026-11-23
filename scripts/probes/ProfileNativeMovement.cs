using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using InkboundAccess.Diagnostics;
using static InkboundAccess.Diagnostics.DevContext;
// Extend the installed movement probe with native application/update timings.
public static class InkboundQuery {
 public static object Run() {
  const BindingFlags F=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
  const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
  var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MovementWorkMetrics")).First(x=>x!=null);
  t.GetMethod("Install").Invoke(null,null);
  var methods=(IDictionary)t.GetField("Methods",F).GetValue(null);
  var harmony=t.GetField("Harmony",F).GetValue(null);var ht=harmony.GetType();var hm=ht.Assembly.GetType("HarmonyLib.HarmonyMethod");
  var patch=ht.GetMethods().Single(m=>m.Name=="Patch"&&m.GetParameters().Length==5);
  var statType=t.GetNestedType("Stat",BindingFlags.NonPublic);var before=Activator.CreateInstance(hm,t.GetMethod("Before",F));var after=Activator.CreateInstance(hm,t.GetMethod("After",F));
  var game=typeof(ShinyShoe.ClientApp).Assembly;int count=0;
  var targets = new List<string> {"ShinyShoe.ClientApp:Update","ShinyShoe.RunSimSystem:Update,UpdateInWorld","ShinyShoe.NetworkSystem:Update","ShinyShoe.SimPredictionSystem:Update","ShinyShoe.SaveGameSystem:Update","ShinyShoe.SaveGameSystemHelper:CreateSaveGameFromWorldState","ShinyShoe.MovementSystem:Update","ShinyShoe.UnitAnimationSystem:Update","ShinyShoe.Ares.WorldClient:Update","ShinyShoe.Ares.WorldEngine:ProcessCommandFrame", "ShinyShoe.InputSystem:UpdateUnityInputSystem", "ShinyShoe.ThreadUtil:InvokeContinuationActions", "ShinyShoe.Ares.CreatePlayerSaveDataHelper:SaveCharacterSheet,TryGetSaveHash,TryGetCharacterInventorySaveHash", "ShinyShoe.Ares.PlayerSaveHashes:CreateAndInitialize", "ShinyShoe.OfflineModeSystem:ApplyPlayerSaveModEvents,HandleServerMessages", "ShinyShoe.OfflineModeSystem+State:OpenWritingSaveFile,CloseWritingSaveFile,MoveSaveFile" };
  foreach(var field in typeof(ShinyShoe.ClientApp).GetFields(I)){
   var system=field.GetValue(ShinyShoe.ClientApp.Inst);
   if(system is ShinyShoe.IEcsSystem)targets.Add(system.GetType().FullName+":Update");
  }
  foreach(string name in targets){
   var parts=name.Split(':');var target=game.GetType(parts[0]);
   if(target==null)continue;
   foreach(var m in target.GetMethods(F|I).Where(m=>m.DeclaringType==target&&parts[1].Split(',').Contains(m.Name)&&!m.ContainsGenericParameters)){
    if(methods.Contains(m))continue;var stat=Activator.CreateInstance(statType,true);statType.GetField("Name",I).SetValue(stat,target.FullName+"."+m.Name);methods.Add(m,stat);patch.Invoke(harmony,new object[]{m,before,after,null,null});count++;
   }
  }
  t.GetMethod("Start").Invoke(null,null);return Object("nativeMethodsAdded",count);
 }
}
