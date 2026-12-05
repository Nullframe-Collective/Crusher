using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class BuildCrusherAssets
{
    private const string Root = "Assets/CR";
    private const string Bundle = "crusher";
    private static readonly string[] SwordSets = { "Skora", "Rekojesc_1", "Rekojesc_2", "Czacha_1_LP", "Czacha_2_LP", "Miecz_1", "Miecz_2", "Miecz_3" };
    private static string Art => Path.GetFullPath(Path.Combine(Application.dataPath, "../.."));

    public static void Build()
    {
        foreach (string folder in new[] { "Models", "Textures", "Fx", "Sounds", "Materials", "Prefabs" })
        {
            Directory.CreateDirectory(Root + "/" + folder);
        }

        Copy(Path.Combine(Art, "Export"), Root + "/Models", "*.fbx");
        Copy(Path.Combine(Art, "Textures"), Root + "/Textures", "*.png");
        Copy(Path.Combine(Art, "Fx"), Root + "/Fx", "*.png");
        Mirror(Path.Combine(Art, "Audio"), Root + "/Sounds");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        foreach (string path in Find(Root + "/Textures", "*.png"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = name.EndsWith("_normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = name.EndsWith("_albedo") || name.EndsWith("_emission");
            importer.alphaSource = name.EndsWith("_ms") ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.maxTextureSize = 2048;
            importer.anisoLevel = 4;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        foreach (string path in Find(Root + "/Fx", "*.png"))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = !path.EndsWith("noise.png");
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = path.EndsWith("noise.png") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        foreach (string path in Sounds())
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            importer.forceToMono = true;
            importer.loadInBackground = false;
            var settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.Vorbis;
            settings.quality = 0.7f;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
        }

        var assets = new List<(string path, string name)>();

        Material helmet = Pbr("Helmet", "helmet", Color.black);
        assets.Add((MakePrefab("kingfrost_helmet", "crusher.kingfrost.helmet", _ => helmet), "crusher.kingfrost.helmet"));

        var swordMats = SwordSets.ToDictionary(set => set, set => Pbr("Frost_" + set, "frost_" + set,
            set == "Miecz_1" ? new Color(0.35f, 0.75f, 1.6f) : Color.black));
        assets.Add((MakePrefab("kingfrost_sword", "crusher.kingfrost.sword", renderer =>
        {
            string set = renderer.sharedMaterial ? renderer.sharedMaterial.name.Replace("Frost_", "") : "";
            return swordMats.TryGetValue(set, out Material mat) ? mat : swordMats[PartSet(renderer.name)];
        }), "crusher.kingfrost.sword"));

        foreach (var (shader, name) in new[] { ("Crusher/Glow", "glow"), ("Crusher/Additive", "additive"), ("Crusher/Alpha", "alpha"), ("Crusher/Ice", "ice") })
        {
            string file = "Crusher" + char.ToUpper(name[0]) + name.Substring(1);
            AssetDatabase.ImportAsset($"{Root}/Shaders/{file}.shader", ImportAssetOptions.ForceSynchronousImport);
            Shader found = AssetDatabase.LoadAssetAtPath<Shader>($"{Root}/Shaders/{file}.shader");
            Require(found && found.isSupported, shader + " compiles");
            string matPath = $"{Root}/Materials/fx_{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(found);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = found;
            if (name == "glow" || name == "ice")
            {
                mat.SetTexture("_Noise", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Fx/noise.png"));
            }
            EditorUtility.SetDirty(mat);
            assets.Add((matPath, "crusher." + name));
        }

        foreach (string path in Find(Root + "/Fx", "*.png"))
        {
            assets.Add((path, "crusher.fx." + Path.GetFileNameWithoutExtension(path)));
        }

        foreach (string path in Sounds())
        {
            assets.Add((path, "crusher.sfx." + Path.GetFileNameWithoutExtension(path)));
        }

        AssetDatabase.SaveAssets();
        string output = Path.Combine(Art, "Bundles");
        Directory.CreateDirectory(output);
        var build = new AssetBundleBuild
        {
            assetBundleName = Bundle,
            assetNames = assets.Select(a => a.path).ToArray(),
            addressableNames = assets.Select(a => a.name).ToArray()
        };
        if (!BuildPipeline.BuildAssetBundles(output, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64))
        {
            throw new InvalidOperationException("Crusher AssetBundle build failed.");
        }

        Verify(Path.Combine(output, Bundle), assets.Select(a => a.name).ToArray());
    }

    public static void BuildMusic()
    {
        string folder = Root + "/Music";
        Directory.CreateDirectory(folder);
        Mirror(Path.Combine(Art, "Music"), folder);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        string[] tracks = Directory.GetFiles(folder).Where(p => SoundTypes.Contains(Path.GetExtension(p).ToLowerInvariant()))
            .Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
        Require(tracks.Length > 0, "music tracks");
        foreach (string path in tracks)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            importer.forceToMono = false;
            importer.loadInBackground = false;
            importer.defaultSampleSettings = new AudioImporterSampleSettings
            {
                loadType = AudioClipLoadType.CompressedInMemory,
                compressionFormat = AudioCompressionFormat.Vorbis,
                quality = 0.7f,
                sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate,
                preloadAudioData = true
            };
            importer.SaveAndReimport();
        }

        string[] names = tracks.Select(p => "crusher.music." + Path.GetFileNameWithoutExtension(p)).ToArray();
        string output = Path.Combine(Art, "Bundles", "Music");
        Directory.CreateDirectory(output);
        var build = new AssetBundleBuild
        {
            assetBundleName = "crusher_music",
            assetNames = tracks,
            addressableNames = names
        };
        if (!BuildPipeline.BuildAssetBundles(output, new[] { build },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64))
        {
            throw new InvalidOperationException("Crusher music bundle build failed.");
        }

        File.Copy(Path.Combine(output, "crusher_music"), Path.Combine(output, "bundle"), true);
        foreach (string extra in Directory.GetFiles(output).Where(p => Path.GetFileName(p) != "bundle"))
        {
            File.Delete(extra);
        }

        AssetBundle bundle = AssetBundle.LoadFromFile(Path.Combine(output, "bundle"));
        Require(bundle, "open music bundle");
        try
        {
            foreach (string name in names)
            {
                Require(bundle.LoadAsset<AudioClip>(name), "music " + name);
            }
        }
        finally
        {
            bundle.Unload(true);
        }

        Debug.Log($"CRUSHER MUSIC VERIFIED {names.Length} tracks, {new FileInfo(Path.Combine(output, "bundle")).Length / 1024} KB");
    }

    private static string PartSet(string part) => part switch
    {
        "Grip" => "Skora",
        "Guard" => "Rekojesc_1",
        "Hilt" => "Rekojesc_2",
        "SkullBack" => "Czacha_2_LP",
        "SkullFront" => "Czacha_1_LP",
        "BladeUpper" => "Miecz_2",
        "BladeLower" => "Miecz_3",
        _ => "Miecz_1"
    };

    private static Material Pbr(string name, string prefix, Color emission)
    {
        string path = $"{Root}/Materials/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.shader = Shader.Find("Standard");
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{prefix}_albedo.png"));
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{prefix}_normal.png"));
        mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{prefix}_ms.png"));
        mat.SetFloat("_GlossMapScale", 0.85f);
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICGLOSSMAP");
        Texture2D emissionMap = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{prefix}_emission.png");
        if (emission.maxColorComponent > 0f && emissionMap)
        {
            mat.SetTexture("_EmissionMap", emissionMap);
            mat.SetColor("_EmissionColor", emission);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
        }

        Require(mat.mainTexture, name + " albedo");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static string MakePrefab(string file, string id, Func<Renderer, Material> material)
    {
        string path = $"{Root}/Models/{file}.fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.globalScale = 1;
        importer.useFileScale = true;
        importer.bakeAxisConversion = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importAnimation = false;
        importer.animationType = ModelImporterAnimationType.None;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.isReadable = false;
        importer.SaveAndReimport();

        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var root = new GameObject(id);
        var copy = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        try
        {
            PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            copy.name = "Model";
            copy.transform.SetParent(root.transform, false);
            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterial = material(renderer);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            Bounds bounds = copy.GetComponentsInChildren<Renderer>()[0].bounds;
            foreach (Renderer renderer in copy.GetComponentsInChildren<Renderer>())
            {
                bounds.Encapsulate(renderer.bounds);
            }

            Debug.Log($"CRUSHER PREFAB {id} center {bounds.center:F3} size {bounds.size:F3}");
            string prefab = $"{Root}/Prefabs/{id}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefab);
            return prefab;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(copy);
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void Verify(string path, string[] names)
    {
        AssetBundle bundle = AssetBundle.LoadFromFile(path);
        Require(bundle, "open bundle");
        try
        {
            foreach (string name in names)
            {
                Require(bundle.LoadAsset(name), "asset " + name);
            }

            Material glow = bundle.LoadAsset<Material>("crusher.glow");
            Require(glow.shader.name == "Crusher/Glow", "glow shader");
            Debug.Log($"CRUSHER VERIFIED {names.Length} assets, {new FileInfo(path).Length / 1024} KB");
        }
        finally
        {
            bundle.Unload(true);
        }
    }

    private static void Copy(string from, string to, string pattern)
    {
        foreach (string file in Directory.GetFiles(from, pattern))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        }
    }

    private static readonly string[] SoundTypes = { ".wav", ".ogg" };

    private static IEnumerable<string> Sounds() =>
        Directory.GetFiles(Root + "/Sounds").Where(p => SoundTypes.Contains(Path.GetExtension(p).ToLowerInvariant())).Select(p => p.Replace('\\', '/')).OrderBy(p => p);

    private static void Mirror(string from, string to)
    {
        var wanted = new HashSet<string>(Directory.GetFiles(from).Where(p => SoundTypes.Contains(Path.GetExtension(p).ToLowerInvariant())).Select(Path.GetFileName), StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.GetFiles(to).Where(p => SoundTypes.Contains(Path.GetExtension(p).ToLowerInvariant())))
        {
            if (!wanted.Contains(Path.GetFileName(file)))
            {
                AssetDatabase.DeleteAsset(file.Replace('\\', '/'));
            }
        }

        foreach (string name in wanted)
        {
            File.Copy(Path.Combine(from, name), Path.Combine(to, name), true);
        }
    }

    private static IEnumerable<string> Find(string folder, string pattern) =>
        Directory.GetFiles(folder, pattern).Select(p => p.Replace('\\', '/')).OrderBy(p => p);

    private static void Require(bool value, string detail)
    {
        if (!value)
        {
            throw new InvalidOperationException("Crusher check failed: " + detail);
        }
    }
}
