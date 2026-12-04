using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
class Program {
 static BinaryReader r;
 static object Value() {
 byte t=r.ReadByte();
 if(t==9) { string g=r.ReadString(); long id=r.ReadInt64(); return new Dictionary<string,object>{{"$typeGuid",g},{"$typeFileId",id},{"value",Value()}}; }
 switch(t) {
 case 1: return Primitive();
 case 2: if(r.ReadByte()!=1) throw new Exception("Enum primitive missing"); return new Dictionary<string,object>{{"$enum",Primitive()}};
 case 3: int n=r.ReadInt32(); var obj=new Dictionary<string,object>(); for(int i=0;i<n;i++){string key=r.ReadString();long start=r.BaseStream.Position;ushort length=r.ReadUInt16();obj.Add(key,Value()); if(length!=0 && r.BaseStream.Position!=start+length)throw new Exception("Field size mismatch: "+key);} End(); return obj;
 case 4: case 5: int count=r.ReadInt32(); var list=new List<object>();for(int i=0;i<count;i++)list.Add(Value());End();return list;
 case 7:return null;
 case 8:return new Dictionary<string,object>{{"$guid",r.ReadString()}};
 default:throw new Exception("Unknown token "+t+" at "+(r.BaseStream.Position-1));
 }
 }
 static void End(){if(r.ReadByte()!=6)throw new Exception("Missing end token");}
 static object Primitive(){int t=r.ReadByte();return t switch {3=>r.ReadBoolean(),4=>r.ReadChar().ToString(),5=>r.ReadSByte(),6=>r.ReadByte(),7=>r.ReadInt16(),8=>r.ReadUInt16(),9=>r.ReadInt32(),10=>r.ReadUInt32(),11=>r.ReadInt64(),12=>r.ReadUInt64(),13=>r.ReadSingle(),14=>r.ReadDouble(),15=>r.ReadDecimal(),18=>r.ReadString(),_=>throw new Exception("Unknown primitive "+t)};}
 static void Main(string[] args) {
 string root=args[0],output=Path.Combine(root,"definitions");Directory.CreateDirectory(output);
 var options=new JsonSerializerOptions{WriteIndented=true,NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals};
 string manifestPath=Directory.GetFiles(Path.Combine(root,"shared-data"),"*.json").Single();
 var manifest=JsonNode.Parse(File.ReadAllText(manifestPath)); File.WriteAllText(Path.Combine(root,"manifest.json"),manifest.ToJsonString(options));
 var lookup=manifest["entries"].AsArray().ToDictionary(e=>e["assetID"]["_guid"].GetValue<string>()+"-"+e["assetID"]["_fileID"].ToString());
 using var index=new StreamWriter(Path.Combine(root,"definitions-index.tsv"));index.WriteLine("Name\tClass\tDataId\tFile");
 var failures=new List<string>();int ok=0;
 foreach(string file in Directory.GetFiles(Path.Combine(root,"shared-data"),"*.bin"))try{
 string key=Path.GetFileNameWithoutExtension(file).Substring(7);lookup.TryGetValue(key,out var entry);
 using(var stream=File.OpenRead(file))using(r=new BinaryReader(stream,Encoding.UTF8)){int version=r.ReadInt32();uint crc=r.ReadUInt32();if(version!=0)throw new Exception("Unexpected version "+version);object data=Value();if(stream.Position!=stream.Length)throw new Exception("Trailing bytes");
 string cls=entry?["className"]?.ToString()??"Unknown",name=entry?["name"]?.ToString()??key;
 string folder=Path.Combine(output,cls.Split('.').Last());Directory.CreateDirectory(folder);
 string safe= name.Split('/').Last();foreach(char c in Path.GetInvalidFileNameChars())safe=safe.Replace(c,'_');if(safe.Length>90)safe=safe[..90];string dest=Path.Combine(folder,safe+"_"+Path.GetFileNameWithoutExtension(file)+".json");
 File.WriteAllText(dest,JsonSerializer.Serialize(new {name,className=cls,dataId=entry?["dataId"]?.ToString(),assetKey=key,version,yamlCrc=crc,fields=data},options));index.WriteLine(name+"\t"+cls+"\t"+entry?["dataId"]+"\t"+Path.GetRelativePath(root,dest));ok++;}
 }catch(Exception ex){failures.Add(Path.GetFileName(file)+": "+ex.Message);}
 File.WriteAllLines(Path.Combine(root,"decode-errors.txt"),failures); Console.WriteLine("Decoded "+ok+" assets; failures: "+failures.Count);if(failures.Count>0)Environment.ExitCode=1;
 }
}
