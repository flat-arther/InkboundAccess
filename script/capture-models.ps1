# Capture prefabs alone through the development server. Limits: docs/world-descriptions.md.
# capture-models.ps1 -Models "name=address;name=address"  Captures each model alone in its idle pose (front, side, back, gameplay angle).
# -Hide leaves out renderers with these exact names, separated by semicolons, such as beams that shrink the subject.
param([string]$Models, [string]$OutDir, [string]$Hide)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$OutDir) { $OutDir = Join-Path $root 'tools/local/world-captures' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$code = @'
var outputs = new List<object>();
var origin = new Vector3(0, 500, 0);
const int S = 640;
foreach (var entry in "__MODELS__".Split(';')) {
  var kv = entry.Split('='); string name = kv[0], address = kv[1];
  var found = UnityEngine.AddressableAssets.Addressables.LoadResourceLocationsAsync(address, typeof(GameObject));
  bool exists = found.WaitForCompletion().Count > 0;
  UnityEngine.AddressableAssets.Addressables.Release(found);
  if (!exists) { outputs.Add(Object("name", name, "error", "not in the asset catalog")); continue; }
  var handle = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(address);
  var holder = new GameObject("InkboundAccess.ModelHolder") { hideFlags = HideFlags.HideAndDontSave };
  holder.SetActive(false);
  var graphs = new List<UnityEngine.Playables.PlayableGraph>();
  GameObject camGo = null; RenderTexture rt = null; Texture2D tex = null, sheet = null; var oldActive = RenderTexture.active;
  try {
    var prefab = handle.WaitForCompletion();
    if (prefab == null) { outputs.Add(Object("name", name, "error", "not found")); continue; }
    holder.transform.position = origin;
    var model = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
    model.transform.localPosition = Vector3.zero; model.transform.localRotation = Quaternion.identity; model.SetActive(true);
    foreach (var u in model.GetComponentsInChildren<AnimatorUpdater>(true)) UnityEngine.Object.DestroyImmediate(u);
    foreach (var m in model.GetComponentsInChildren<MonoBehaviour>(true)) if (m != null) m.enabled = false;
    foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name == "Loot Visuals Root") t.gameObject.SetActive(true);
    foreach (var s in model.GetComponentsInChildren<SkinnedMeshRenderer>(true)) s.updateWhenOffscreen = true;
    holder.SetActive(true);
    var poses = new List<string>();
    foreach (var a in model.GetComponentsInChildren<Animator>()) {
      var clips = a.runtimeAnimatorController == null ? new AnimationClip[0] : a.runtimeAnimatorController.animationClips;
      var idle = clips.Where(c => c != null && c.name.ToLowerInvariant().Contains("idle") && !c.name.ToLowerInvariant().Contains("attack")).OrderBy(c => c.name.Length).FirstOrDefault();
      if (idle == null) { poses.Add(a.name + ": NO IDLE (" + string.Join("|", clips.Where(c => c != null).Select(c => c.name).Distinct().Take(5)) + ")"); continue; }
      a.enabled = true; a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
      var graph = UnityEngine.Playables.PlayableGraph.Create("InkboundAccess.Capture"); graphs.Add(graph);
      graph.SetTimeUpdateMode(UnityEngine.Playables.DirectorUpdateMode.Manual);
      var clip = UnityEngine.Animations.AnimationClipPlayable.Create(graph, idle);
      var output = UnityEngine.Animations.AnimationPlayableOutput.Create(graph, "pose", a);

      UnityEngine.Playables.PlayableOutputExtensions.SetSourcePlayable(output, clip);
      graph.Play(); graph.Evaluate(0.1f);
      poses.Add(a.name + ": " + idle.name);
    }
    foreach (var h in model.GetComponentsInChildren<Renderer>(true)) if (Array.IndexOf("__HIDE__".Split(';'), h.name) >= 0) h.enabled = false;
    var rends = model.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
    if (rends.Length == 0) { outputs.Add(Object("name", name, "prefab", prefab.name, "error", "no visible mesh")); continue; }
    var b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds);
    rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32); tex = new Texture2D(S, S, TextureFormat.RGB24, false); sheet = new Texture2D(S * 2, S * 2, TextureFormat.RGB24, false);
    camGo = new GameObject("InkboundAccess.Capture") { hideFlags = HideFlags.HideAndDontSave };
    var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt; cam.fieldOfView = 20; cam.nearClipPlane = 0.05f; cam.farClipPlane = 175;
    cam.cullingMask = unchecked((int)4294965855u); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.45f, 0.45f, 0.45f);
    var extra = camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
    extra.renderPostProcessing = false; extra.requiresDepthTexture = true; extra.requiresColorTexture = true;
    float dist = Mathf.Max(b.extents.magnitude, 0.2f) / 0.17365f * 1.02f;
    var views = new[] { new Vector2(180, 10), new Vector2(90, 10), new Vector2(0, 10), new Vector2(225, 45) };
    for (int k = 0; k < 4; k++) {
      camGo.transform.rotation = Quaternion.Euler(views[k].y, views[k].x, 0); camGo.transform.position = b.center - camGo.transform.forward * dist;
      cam.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply();
      sheet.SetPixels32((k % 2) * S, k < 2 ? S : 0, S, S, tex.GetPixels32());
    }
    sheet.Apply();
    string path = System.IO.Path.Combine(@"__OUT__", name + ".png");
    System.IO.File.WriteAllBytes(path, ImageConversion.EncodeToPNG(sheet));
    outputs.Add(Object("name", name, "prefab", prefab.name, "size", b.size.ToString(), "poses", poses, "parts", rends.Select(r => r.name).Take(15).ToArray(), "file", path));
  } catch (Exception e) { outputs.Add(Object("name", name, "error", e.ToString())); }
  finally {
    RenderTexture.active = oldActive;
    foreach (var g in graphs) if (g.IsValid()) g.Destroy();
    if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
    UnityEngine.Object.DestroyImmediate(holder);
    if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
    if (tex != null) UnityEngine.Object.Destroy(tex);
    if (sheet != null) UnityEngine.Object.Destroy(sheet);
    UnityEngine.AddressableAssets.Addressables.Release(handle);
  }
}
return outputs;
'@
[void][IO.Directory]::CreateDirectory($OutDir)
& (Join-Path $PSScriptRoot 'invoke-http.ps1') -Command eval -Code ($code.Replace('__MODELS__', $Models).Replace('__OUT__', $OutDir).Replace('__HIDE__', $Hide))
