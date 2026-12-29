# Run with Cosmetics open in a Debug session. Only the preview is changed.
param([ValidatePattern('^[a-zA-Z0-9]+$')][string[]]$Ids,
    [ValidateRange(64,1024)][int]$Size = 192, [ValidateRange(2,64)][int]$Frames = 16)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$Ids) {
    $Ids = Import-Csv "$root/docs/data/cosmetic-artwork-player-art.csv" | Where-Object { $_.slot -eq '10' -and $_.kind -eq 'Normal' } | ForEach-Object { $_.dataId }
}
$code = @'
using CD=ShinyShoe.Ares.SharedSOs.CosmeticData;
using FX=ShinyShoe.Ares.FxStateCosmeticEmote;
object field(object x,string n)=>x.GetType().GetField(n,(BindingFlags)60).GetValue(x);
CD cos(string id)=>App.AssetLibrary.TryGetData<CD>(id,out var c)?c:null;
var pv=UnityEngine.Object.FindObjectOfType<CosmeticsScreenVisual>().CharacterPreview;
var stage=(CharacterPreviewStaging)field(pv,"previewStaging");
var cam=stage.PreviewCamera;
if (__SIZE__*__FRAMES__>SystemInfo.maxTextureSize) throw new ArgumentException("Contact sheet exceeds maximum texture width.");
var folder=@"__ROOT__\tools\local\emotes\";
System.IO.Directory.CreateDirectory(folder);
string info(FX.EmoteAnimationData a)=>string.Join("/",new[]{a.transitionInAnim,a.emoteAnim,a.transitionOutAnim}.Select(c=>c.clip==null?"-":c.clip.name+":"+c.clip.length+":"+c.clip.isLooping+":"+c.clipWrapModeOverride));
void shoot(RenderTexture t){
    var pos=cam.transform.position; var rot=cam.transform.rotation;
    var size=cam.orthographicSize; var target=cam.targetTexture;
    try {
        cam.targetTexture=t; cam.orthographicSize=(float)155/100;
        var c=stage.PlayerUnitController.transform.position+Vector3.up*132/100;
        cam.transform.position=c+new Vector3(0,(float)7/10,4); cam.transform.LookAt(c); cam.Render();
    } finally {
        cam.transform.SetPositionAndRotation(pos,rot); cam.orthographicSize=size; cam.targetTexture=target;
    }
}
System.Collections.IEnumerator capture(){
    int s=__SIZE__, frames=__FRAMES__;
    foreach(var id in "__IDS__".Split(',')){
        pv.StopPlayingEmote();
        yield return null; yield return null;
        pv.PlayEmote(cos(id));
        FX f=null;
        for(int j=0;j<100 && f==null;j++){
            yield return null;
            f=Resources.FindObjectsOfTypeAll<FX>().FirstOrDefault(x=>x.IsPreviewMode && x.BoundUnitController==stage.PlayerUnitController && x.CosmeticDataGuid==id && x.IsPlaying);
        }
        if(f==null){System.IO.File.AppendAllText(folder+"missing.txt",id+"\n");continue;}
        var clips=typeof(FX).GetFields((BindingFlags)60).Where(p=>p.FieldType==typeof(FX.EmoteAnimationData)).Select(p=>info((FX.EmoteAnimationData)p.GetValue(f))).ToArray();
        var a=(FX.EmoteAnimationData)field(f,"universalAnim");
        float duration=new[]{a.transitionInAnim,a.emoteAnim,a.transitionOutAnim}.Sum(x=>x.clip==null?0:x.clip.length);
        if(duration==0) duration=3;
        System.IO.File.WriteAllText(folder+id+".txt",f.Style+"|"+string.Join("|",clips));
        var sheet=new Texture2D(s*frames,s,TextureFormat.RGB24,false);
        var t=RenderTexture.GetTemporary(s,s,24);
        try {
            float start=Time.time;
            for(int k=0;k<frames;k++){
                while(Time.time-start<duration*k/frames) yield return null;
                var old=RenderTexture.active;
                try {shoot(t); RenderTexture.active=t; sheet.ReadPixels(new Rect(0,0,s,s),k*s,0);}
                finally {RenderTexture.active=old;}
            }
            System.IO.File.WriteAllBytes(folder+id+".jpg",sheet.EncodeToJPG(94));
        } finally {RenderTexture.ReleaseTemporary(t);UnityEngine.Object.Destroy(sheet);}
    }
    pv.StopPlayingEmote();
}
pv.StartCoroutine(capture());
'@
$code = $code.Replace('__ROOT__',$root).Replace('__SIZE__',"$Size").Replace('__FRAMES__',"$Frames").Replace('__IDS__',($Ids -join ','))
$result = Invoke-RestMethod http://127.0.0.1:8771/eval -Method Post -Body $code -ContentType text/plain
if (!$result.ok) { throw $result.error }
