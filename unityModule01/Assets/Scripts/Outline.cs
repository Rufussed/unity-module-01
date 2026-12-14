//
//  Outline.cs
//  QuickOutline
//
//  Created by Chris Nolet on 3/30/18.
//  Copyright © 2018 Chris Nolet. All rights reserved.
//
//  Modified 2026 by rlane (42 Berlin, unity-module-01):
//  - Effects: pulsing width, rainbow colour cycle (pick colours, speed,
//    intensity for Bloom glow), brightness shimmer, random phase per object
//  - Skips MeshFilters with no mesh instead of throwing
//

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DisallowMultipleComponent]

public class Outline : MonoBehaviour {
  private static HashSet<Mesh> registeredMeshes = new HashSet<Mesh>();

  public enum Mode {
    OutlineAll,
    OutlineVisible,
    OutlineHidden,
    OutlineAndSilhouette,
    SilhouetteOnly
  }

  public Mode OutlineMode {
    get { return outlineMode; }
    set {
      outlineMode = value;
      needsUpdate = true;
    }
  }

  public Color OutlineColor {
    get { return outlineColor; }
    set {
      outlineColor = value;
      needsUpdate = true;
    }
  }

  public float OutlineWidth {
    get { return outlineWidth; }
    set {
      outlineWidth = value;
      needsUpdate = true;
    }
  }

  [Serializable]
  private class ListVector3 {
    public List<Vector3> data;
  }

  [Serializable]
  private class RainbowColours {
    public bool red = true;
    public bool orange = true;
    public bool yellow = true;
    public bool green = true;
    public bool blue = true;
    public bool indigo = true;
    public bool violet = true;

    // Index matches RainbowPalette
    public bool IsOn(int index) {
      switch (index) {
        case 0: return red;
        case 1: return orange;
        case 2: return yellow;
        case 3: return green;
        case 4: return blue;
        case 5: return indigo;
        case 6: return violet;
        default: return false;
      }
    }
  }

  private static readonly Color[] RainbowPalette = {
    new Color(1f, 0f, 0f),    // red
    new Color(1f, 0.5f, 0f),  // orange
    new Color(1f, 1f, 0f),    // yellow
    new Color(0f, 1f, 0f),    // green
    new Color(0f, 0.3f, 1f),  // blue
    new Color(0.3f, 0f, 1f),  // indigo
    new Color(0.7f, 0f, 1f),  // violet
  };

  private readonly List<Color> activeColours = new List<Color>(7);

  [SerializeField]
  private Mode outlineMode;

  [SerializeField]
  private Color outlineColor = Color.white;

  [SerializeField, Range(0f, 10f)]
  private float outlineWidth = 2f;

  [Header("Effects")]

  [SerializeField, Tooltip("Pulse the outline width between Pulse Min Width and Pulse Max Width.")]
  private bool pulseWidth;

  [SerializeField, Range(0f, 10f)]
  private float pulseMinWidth = 2f;

  [SerializeField, Range(0f, 10f)]
  private float pulseMaxWidth = 6f;

  [SerializeField, Min(0f)]
  private float pulseSpeed = 3f;

  [SerializeField, Tooltip("Cycle the outline through the ticked rainbow colours (replaces Outline Color).")]
  private bool cycleColour;

  [SerializeField, Tooltip("Tick the colours to include in the cycle.")]
  private RainbowColours rainbowColours = new RainbowColours();

  [SerializeField, Min(0f), Tooltip("Colours per second.")]
  private float colourSpeed = 1f;

  [SerializeField, Min(0f), Tooltip("Brightness of the cycled colours. Above 1 glows when Bloom is enabled.")]
  private float colourIntensity = 1f;

  [SerializeField, Tooltip("Randomly flicker the outline brightness for a shimmer.")]
  private bool shimmer;

  [SerializeField, Range(0f, 1f)]
  private float shimmerAmount = 0.4f;

  [SerializeField, Min(0f)]
  private float shimmerSpeed = 8f;

  [SerializeField, Tooltip("Start each outline's effects at a random point so copies don't animate in sync.")]
  private bool randomPhase = true;

  private float phase;

  private bool HasEffects => pulseWidth || cycleColour || shimmer;

  [Header("Optional")]

  [SerializeField, Tooltip("Precompute enabled: Per-vertex calculations are performed in the editor and serialized with the object. "
  + "Precompute disabled: Per-vertex calculations are performed at runtime in Awake(). This may cause a pause for large meshes.")]
  private bool precomputeOutline;

  [SerializeField, HideInInspector]
  private List<Mesh> bakeKeys = new List<Mesh>();

  [SerializeField, HideInInspector]
  private List<ListVector3> bakeValues = new List<ListVector3>();

  private Renderer[] renderers;
  private Material outlineMaskMaterial;
  private Material outlineFillMaterial;

  private bool needsUpdate;

  void Awake() {

    // Cache renderers
    renderers = GetComponentsInChildren<Renderer>();

    // Instantiate outline materials
    outlineMaskMaterial = Instantiate(Resources.Load<Material>(@"Materials/OutlineMask"));
    outlineFillMaterial = Instantiate(Resources.Load<Material>(@"Materials/OutlineFill"));

    outlineMaskMaterial.name = "OutlineMask (Instance)";
    outlineFillMaterial.name = "OutlineFill (Instance)";

    // Retrieve or generate smooth normals
    LoadSmoothNormals();

    // Offset effects per object so copies don't animate in sync
    phase = randomPhase ? UnityEngine.Random.value * 100f : 0f;

    // Apply material properties immediately
    needsUpdate = true;
  }

  void OnEnable() {
    foreach (var renderer in renderers) {

      // Append outline shaders
      var materials = renderer.sharedMaterials.ToList();

      materials.Add(outlineMaskMaterial);
      materials.Add(outlineFillMaterial);

      renderer.materials = materials.ToArray();
    }
  }

  void OnValidate() {

    // Update material properties
    needsUpdate = true;

    // Clear cache when baking is disabled or corrupted
    if (!precomputeOutline && bakeKeys.Count != 0 || bakeKeys.Count != bakeValues.Count) {
      bakeKeys.Clear();
      bakeValues.Clear();
    }

    // Generate smooth normals when baking is enabled
    if (precomputeOutline && bakeKeys.Count == 0) {
      Bake();
    }
  }

  void Update() {
    // Effects animate, so they need refreshing every frame.
    if (needsUpdate || HasEffects) {
      needsUpdate = false;

      UpdateMaterialProperties();
    }
  }

  void OnDisable() {
    foreach (var renderer in renderers) {

      // Remove outline shaders
      var materials = renderer.sharedMaterials.ToList();

      materials.Remove(outlineMaskMaterial);
      materials.Remove(outlineFillMaterial);

      renderer.materials = materials.ToArray();
    }
  }

  void OnDestroy() {

    // Destroy material instances
    Destroy(outlineMaskMaterial);
    Destroy(outlineFillMaterial);
  }

  void Bake() {

    // Generate smooth normals for each mesh
    var bakedMeshes = new HashSet<Mesh>();

    foreach (var meshFilter in GetComponentsInChildren<MeshFilter>()) {

      // Skip duplicates
      if (!bakedMeshes.Add(meshFilter.sharedMesh)) {
        continue;
      }

      // Serialize smooth normals
      var smoothNormals = SmoothNormals(meshFilter.sharedMesh);

      bakeKeys.Add(meshFilter.sharedMesh);
      bakeValues.Add(new ListVector3() { data = smoothNormals });
    }
  }

  void LoadSmoothNormals() {

    // Retrieve or generate smooth normals
    foreach (var meshFilter in GetComponentsInChildren<MeshFilter>()) {
      // Skip mesh filters with no mesh assigned (would throw and disable this component)
      if (meshFilter.sharedMesh == null) {
        continue;
      }

      // Skip if smooth normals have already been adopted
      if (!registeredMeshes.Add(meshFilter.sharedMesh)) {
        continue;
      }

      // Retrieve or generate smooth normals
      var index = bakeKeys.IndexOf(meshFilter.sharedMesh);
      var smoothNormals = (index >= 0) ? bakeValues[index].data : SmoothNormals(meshFilter.sharedMesh);

      // Store smooth normals in UV3
      meshFilter.sharedMesh.SetUVs(3, smoothNormals);

      // Combine submeshes
      var renderer = meshFilter.GetComponent<Renderer>();

      if (renderer != null) {
        CombineSubmeshes(meshFilter.sharedMesh, renderer.sharedMaterials);
      }
    }

    // Clear UV3 on skinned mesh renderers
    foreach (var skinnedMeshRenderer in GetComponentsInChildren<SkinnedMeshRenderer>()) {

      // Skip if UV3 has already been reset
      if (!registeredMeshes.Add(skinnedMeshRenderer.sharedMesh)) {
        continue;
      }

      // Clear UV3
      skinnedMeshRenderer.sharedMesh.uv4 = new Vector2[skinnedMeshRenderer.sharedMesh.vertexCount];

      // Combine submeshes
      CombineSubmeshes(skinnedMeshRenderer.sharedMesh, skinnedMeshRenderer.sharedMaterials);
    }
  }

  List<Vector3> SmoothNormals(Mesh mesh) {

    // Group vertices by location
    var groups = mesh.vertices.Select((vertex, index) => new KeyValuePair<Vector3, int>(vertex, index)).GroupBy(pair => pair.Key);

    // Copy normals to a new list
    var smoothNormals = new List<Vector3>(mesh.normals);

    // Average normals for grouped vertices
    foreach (var group in groups) {

      // Skip single vertices
      if (group.Count() == 1) {
        continue;
      }

      // Calculate the average normal
      var smoothNormal = Vector3.zero;

      foreach (var pair in group) {
        smoothNormal += smoothNormals[pair.Value];
      }

      smoothNormal.Normalize();

      // Assign smooth normal to each vertex
      foreach (var pair in group) {
        smoothNormals[pair.Value] = smoothNormal;
      }
    }

    return smoothNormals;
  }

  void CombineSubmeshes(Mesh mesh, Material[] materials) {

    // Skip meshes with a single submesh
    if (mesh.subMeshCount == 1) {
      return;
    }

    // Skip if submesh count exceeds material count
    if (mesh.subMeshCount > materials.Length) {
      return;
    }

    // Append combined submesh
    mesh.subMeshCount++;
    mesh.SetTriangles(mesh.triangles, mesh.subMeshCount - 1);
  }

  // Blends smoothly from each ticked rainbow colour to the next, looping.
  Color CycleColour() {
    activeColours.Clear();
    for (var i = 0; i < RainbowPalette.Length; i++) {
      if (rainbowColours.IsOn(i)) {
        activeColours.Add(RainbowPalette[i]);
      }
    }

    // Nothing ticked: fall back to the normal outline colour
    if (activeColours.Count == 0) {
      return outlineColor;
    }

    var t = Time.time * colourSpeed + phase;
    var index = Mathf.FloorToInt(t) % activeColours.Count;
    var next = (index + 1) % activeColours.Count;
    var blend = Mathf.SmoothStep(0f, 1f, t - Mathf.Floor(t));

    var colour = Color.Lerp(activeColours[index], activeColours[next], blend);
    colour.r *= colourIntensity;
    colour.g *= colourIntensity;
    colour.b *= colourIntensity;
    colour.a = outlineColor.a;
    return colour;
  }

  // Outline colour after effects (colour cycle, shimmer) are applied.
  Color CurrentColor() {
    var colour = cycleColour ? CycleColour() : outlineColor;

    if (shimmer) {
      // Smooth random brightness wobble around 1.
      var noise = Mathf.PerlinNoise(phase, Time.time * shimmerSpeed);
      var brightness = 1f + shimmerAmount * (noise * 2f - 1f);
      colour.r *= brightness;
      colour.g *= brightness;
      colour.b *= brightness;
    }

    return colour;
  }

  // Outline width after the pulse effect is applied.
  float CurrentWidth() {
    if (!pulseWidth) {
      return outlineWidth;
    }

    var t = (Mathf.Sin((Time.time + phase) * pulseSpeed) + 1f) * 0.5f;
    return Mathf.Lerp(pulseMinWidth, pulseMaxWidth, t);
  }

  void UpdateMaterialProperties() {
    var colour = CurrentColor();
    var width = CurrentWidth();

    // Apply properties according to mode
    outlineFillMaterial.SetColor("_OutlineColor", colour);

    switch (outlineMode) {
      case Mode.OutlineAll:
        outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        outlineFillMaterial.SetFloat("_OutlineWidth", width);
        break;

      case Mode.OutlineVisible:
        outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        outlineFillMaterial.SetFloat("_OutlineWidth", width);
        break;

      case Mode.OutlineHidden:
        outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Greater);
        outlineFillMaterial.SetFloat("_OutlineWidth", width);
        break;

      case Mode.OutlineAndSilhouette:
        outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
        outlineFillMaterial.SetFloat("_OutlineWidth", width);
        break;

      case Mode.SilhouetteOnly:
        outlineMaskMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.LessEqual);
        outlineFillMaterial.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Greater);
        outlineFillMaterial.SetFloat("_OutlineWidth", 0f);
        break;
    }
  }
}
