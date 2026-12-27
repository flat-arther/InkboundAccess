using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NodeUI;
using InkboundAccess.Buffers;
using InkboundAccess.Diagnostics;
public static class InkboundQuery {
 public static object Run() {
  const BindingFlags F=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
  var collection=(UIManager.Instance.Attachment as InkboundAccess.Buffers.ReviewBuffers).Collection;
  var sources=(IEnumerable)typeof(BufferCollection).GetField("_sources",F).GetValue(collection);
  var filter=(Func<string,string>)typeof(BufferCollection).GetField("_filterLine",F).GetValue(collection);
  var result=new List<object>();
  foreach(var source in sources) {
   var collect=(Func<IEnumerable<ReviewBuffer>>)source.GetType().GetField("Collect",F).GetValue(source);
   var w=Stopwatch.StartNew(); var buffers=collect()?.ToArray(); double collectMs=w.Elapsed.TotalMilliseconds;
   if(buffers==null)continue;
   foreach(var b in buffers) {
    w.Restart(); var lines=b.GetLines(); double getMs=w.Elapsed.TotalMilliseconds;
    w.Restart(); var keys=b.GetLineKeys?.Invoke(); double keysMs=w.Elapsed.TotalMilliseconds;
    w.Restart(); var filtered=lines.Select(filter).ToArray(); double filterMs=w.Elapsed.TotalMilliseconds;
    result.Add(DevContext.Object("key",b.Key,"lines",lines.Count,"chars",lines.Sum(l=>l?.Length??0),"sourceMs",collectMs,"getLinesMs",getMs,"getKeysMs",keysMs,"filterMs",filterMs));
   }
  }
  return result;
 }
}
