# Capture the loaded world through the development server, with the window hidden.
# capture-world.ps1 -Shots "name,x,y,z,yaw,pitch,dist,fov;..."  Renders one or more shots with a temporary gameplay-matched camera.
param([string]$Shots, [string]$OutDir, [int]$W = 1280, [int]$H = 720)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$OutDir) { $OutDir = Join-Path $root 'tools/local/world-captures' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$code = @'
var ci = System.Globalization.CultureInfo.InvariantCulture;
var outputs = new List<object>();
var go = new GameObject("InkboundAccess.Capture") { hideFlags = HideFlags.HideAndDontSave };
var rt = new RenderTexture(__W__, __H__, 24, RenderTextureFormat.ARGB32);
var tex = new Texture2D(__W__, __H__, TextureFormat.RGB24, false);
var oldActive = RenderTexture.active;
try {
  var cam = go.AddComponent<Camera>(); cam.enabled = false;
  cam.nearClipPlane = 0.1f; cam.farClipPlane = 175f; cam.cullingMask = unchecked((int)4294965855u);
  cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true; cam.useOcclusionCulling = false; cam.targetTexture = rt;
  var extra = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
  extra.renderPostProcessing = true; extra.requiresDepthTexture = true; extra.requiresColorTexture = true;
  foreach (var shot in "__SHOTS__".Split(';')) {
    var p = shot.Split(','); var f = p.Skip(1).Select(v => float.Parse(v, ci)).ToArray();
    var target = new Vector3(f[0], f[1], f[2]);
    go.transform.rotation = Quaternion.Euler(f[4], f[3], 0);
    go.transform.position = target - go.transform.forward * f[5];
    cam.fieldOfView = f[6];
    cam.Render();
    RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, __W__, __H__), 0, 0); tex.Apply();
    var px = tex.GetPixels32(); double mean = 0; for (int i = 0; i < px.Length; i += 97) mean += (px[i].r + px[i].g + px[i].b) / 3.0; mean /= (px.Length / 97 + 1);
    string path = System.IO.Path.Combine(@"__OUT__", p[0] + ".png");
    System.IO.File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
    outputs.Add(Object("file", path, "mean", Math.Round(mean, 1), "camera", go.transform.position.ToString()));
  }
} finally {
  RenderTexture.active = oldActive; rt.Release();
  UnityEngine.Object.Destroy(go); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(tex);
}
return outputs;
'@
[void][IO.Directory]::CreateDirectory($OutDir)
$code = $code.Replace('__SHOTS__', $Shots).Replace('__OUT__', $OutDir).Replace('__W__', "$W").Replace('__H__', "$H")
& (Join-Path $PSScriptRoot 'invoke-http.ps1') -Command eval -Code $code
