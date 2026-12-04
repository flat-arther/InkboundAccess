using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Diagnostics;
using InkboundAccess.Diagnostics;
using static InkboundAccess.Diagnostics.DevContext;
public static class InkboundQuery {
 public static object Run(){
  const BindingFlags F=BindingFlags.Static|BindingFlags.NonPublic;
  const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic;
  var types=AppDomain.CurrentDomain.GetAssemblies();
  var lt=types.Select(a=>a.GetType("MovementIntervals")).First(t=>t!=null);
  var wt=types.Select(a=>a.GetType("MovementWorkMetrics")).First(t=>t!=null);
  var frames=(Array)lt.GetField("Frames",F).GetValue(null);int nf=(int)lt.GetField("Count",F).GetValue(null);
  var ff=frames.GetType().GetElementType().GetFields(I).ToDictionary(f=>f.Name);
  Func<int,string,object> read=(i,k)=>ff[k].GetValue(frames.GetValue(i));
  var calls=(Array)wt.GetField("Calls",F).GetValue(null);int nc=(int)wt.GetField("Count",F).GetValue(null);
  var cf=calls.GetType().GetElementType().GetFields(I).ToDictionary(f=>f.Name);
  double offset=((long)wt.GetField("Began",F).GetValue(null)-(long)lt.GetField("Began",F).GetValue(null))/(double)Stopwatch.Frequency;
  var events=new List<(string Name,double Start,double End,int Gc)>();
  for(int i=0;i<nc;i++){var c=calls.GetValue(i);var s=cf["Stat"].GetValue(c);string name=(string)s.GetType().GetField("Name",I).GetValue(s);double start=(double)cf["Start"].GetValue(c)+offset;events.Add((name,start,start+(double)cf["Ms"].GetValue(c)/1000,(int)cf["Gc"].GetValue(c)));}
  return Enumerable.Range(1,nf-1).OrderByDescending(i=>(double)read(i,"Ms")).Take(16).Select(i=>{
   double begin=(double)read(i-1,"Seconds"),end=(double)read(i,"Seconds");
   var overlapping=events.Where(e=>e.End>begin&&e.Start<end).Select(e=>(e.Name,Ms:Math.Max(0,Math.Min(e.End,end)-Math.Max(e.Start,begin))*1000,e.Gc)).ToArray();
   return Object("frame",read(i,"Number"),"intervalMs",read(i,"Ms"),"gc0",read(i,"Gc"),"keys",read(i,"Keys"),
    "timedModCallbacksMs",overlapping.Where(e=>e.Name.StartsWith("tick:")).Sum(e=>e.Ms),
    "nativePreviewMs",overlapping.Where(e=>e.Name=="ShinyShoe.CombatPreviewSystem.Update").Sum(e=>e.Ms),
    "largestCalls",overlapping.OrderByDescending(e=>e.Ms).Take(10).Select(e=>Object("method",e.Name,"overlapMs",e.Ms,"gc0",e.Gc)).ToArray());
  }).ToArray();
 }
}
