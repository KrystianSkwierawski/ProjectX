using System.IO;
using UnityEditor;
using UnityEngine;

// Renders the existing held-tool meshes into Resources icons without modifying their prefabs.
public static class ProfessionToolIconAuthoring
{
    private const string Output = "Assets/Resources/Icons";

    [MenuItem("ProjectX/Author profession tool icons")]
    public static void Generate()
    {
        GenerateTool("FishingRodHeld", "BasicFishingRod", "FineFishingRod", "FishingToolTemplate");
        GenerateTool("SickleHeld", "BasicSickle", "FineSickle", "HerbalismToolTemplate");
        GenerateTool("AxeHeld", "BasicAxe", "FineAxe", "LumberjackToolTemplate");
        GenerateTool("PicaxeHeld", "BasicPickaxe", "FinePickaxe", "MiningToolTemplate");
        AssetDatabase.Refresh();

        foreach (var name in new[] { "BasicFishingRod", "FineFishingRod", "BasicSickle", "FineSickle", "BasicAxe", "FineAxe", "BasicPickaxe", "FinePickaxe", "FishingToolTemplate", "HerbalismToolTemplate", "LumberjackToolTemplate", "MiningToolTemplate" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{Output}/{name}.png");
            importer.textureType = TextureImporterType.Sprite;
            importer.maxTextureSize = 256;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
    }

    private static void GenerateTool(string prefabName, string basic, string fine, string template)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Characters/Duck/{prefabName}.prefab");
        var instance = Object.Instantiate(prefab);
        var renderers = instance.GetComponentsInChildren<MeshRenderer>();
        var bounds = renderers[0].bounds;

        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        // Held props face the swing plane in world space; use their broad side for UI.
        if (bounds.size.z > bounds.size.x)
        {
            instance.transform.Rotate(Vector3.up, 90, Space.World);
        }

        instance.transform.Rotate(Vector3.forward, -35, Space.World);
        bounds = renderers[0].bounds;

        foreach (var renderer in renderers)
        {
            bounds.Encapsulate(renderer.bounds);
        }

        var preview = new PreviewRenderUtility();
        preview.camera.orthographic = true;
        preview.camera.orthographicSize = Mathf.Max(bounds.size.x, bounds.size.y) * .6f;
        preview.camera.transform.position = bounds.center + new Vector3(0, 0, -10);
        preview.camera.transform.rotation = Quaternion.identity;
        preview.camera.clearFlags = CameraClearFlags.SolidColor;
        preview.camera.backgroundColor = Color.clear;
        preview.camera.nearClipPlane = .01f;
        preview.camera.farClipPlane = 100;
        preview.lights[0].intensity = 1.4f;
        preview.lights[0].transform.rotation = Quaternion.Euler(40, 30, 0);
        preview.lights[1].intensity = .8f;
        preview.BeginPreview(new Rect(0, 0, 256, 256), GUIStyle.none);

        foreach (var renderer in renderers)
        {
            var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
            var materials = renderer.sharedMaterials;

            for (var i = 0; i < mesh.subMeshCount && i < materials.Length; i++)
            {
                preview.DrawMesh(mesh, renderer.transform.localToWorldMatrix, materials[i], i);
            }
        }

        preview.camera.Render();
        var rendered = preview.EndPreview();
        var target = RenderTexture.GetTemporary(256, 256, 0, RenderTextureFormat.ARGB32);
        Graphics.Blit(rendered, target);
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        var texture = new Texture2D(256, 256, TextureFormat.RGBA32, false);
        texture.ReadPixels(new Rect(0, 0, 256, 256), 0, 0);
        texture.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Write(texture, basic, false, false);
        Write(texture, fine, false, true);
        Write(texture, template, true, false);
        Object.DestroyImmediate(texture);
        preview.Cleanup();
        Object.DestroyImmediate(instance);
    }

    private static void Write(Texture2D source, string name, bool muted, bool fine)
    {
        var pixels = source.GetPixels();

        for (var i = 0; i < pixels.Length; i++)
        {
            var color = pixels[i];

            if (muted)
            {
                pixels[i] = new Color(.53f, .58f, .61f, color.a * .8f);
            }
            else if (fine)
            {
                pixels[i] = new Color(Mathf.Min(1, color.r * 1.15f), Mathf.Min(1, color.g * 1.08f), color.b, color.a);
            }
        }

        var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
        copy.SetPixels(pixels);
        copy.Apply();
        File.WriteAllBytes($"{Output}/{name}.png", copy.EncodeToPNG());
        Object.DestroyImmediate(copy);
    }
}
