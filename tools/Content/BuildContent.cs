using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Runs only in the isolated content project. The build references the original
// Valheim scripts for serialization. Only prefab data and art enter the bundle.
public static class BuildContent
{
    const string Folder = "Assets/FineDining/";
    const string Bundle = "fd_content";

    static T Save<T>(T asset, string path) where T : Object
    {
        AssetDatabase.CreateAsset(asset, Folder + path);
        return asset;
    }

    static Material MaterialFor(string name, string shaderName)
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + shaderName + ".shader");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException(shaderName);
        return Save(new Material(shader), name + ".mat");
    }

    static string Texture(string name, bool icon)
    {
        string path = Folder + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (icon)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
        }
        if ((icon || name == "Icebox") && !importer.DoesSourceTextureHaveAlpha())
            throw new IOException("Missing alpha channel in " + path);
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = icon ? FilterMode.Bilinear : FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = !icon;
        importer.alphaIsTransparency = icon;
        importer.isReadable = icon;
        importer.SaveAndReimport();
        return path;
    }

    static Mesh ReadMesh(GameObject model, string name, Vector3 expectedSize)
    {
        var filter = model.GetComponentsInChildren<MeshFilter>().Single(f => f.name == name);
        var source = filter.sharedMesh;
        // Valheim's runtime NavMesh builder reads the collider's triangles.
        // Only the collision envelope needs a readable copy in the player.
        var mesh = name == "Envelope" ? new Mesh() : Object.Instantiate(source);
        var matrix = filter.transform.localToWorldMatrix;
        var points = source.vertices;
        var normals = source.normals;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = matrix.MultiplyPoint3x4(points[i]);
            normals[i] = matrix.MultiplyVector(normals[i]).normalized;
        }
        mesh.name = name;
        mesh.vertices = points;
        mesh.normals = normals;
        if (name == "Envelope") mesh.triangles = source.triangles;
        mesh.RecalculateBounds();
        if (name == "Body" || name == "Lid")
        {
            var span = mesh.uv3;
            if (span.Length != points.Length || mesh.uv2.Length != points.Length ||
                mesh.triangles.Count(i => span[i].x > 0) != (name == "Body" ? 24 : 6))
                throw new InvalidDataException("Expected flow UVs only on the outer Icebox panels");
        }
        Debug.Log($"{name} size={mesh.bounds.size:F5} centre={mesh.bounds.center:F5} triangles={mesh.triangles.Length/3}");
        if ((mesh.bounds.size - expectedSize).magnitude > .002f || mesh.subMeshCount != 1 ||
            (name != "Envelope" && mesh.uv.Length != mesh.vertexCount))
            throw new InvalidDataException("Check units, submeshes and UVs for " + name);
        if (name == "Envelope" && (mesh.bounds.center - new Vector3(0, .53255f, -.00245f)).magnitude > .001f)
            throw new InvalidDataException("Unexpected collision pivot or orientation");
        return Save(mesh, name + ".asset");
    }

    static GameObject Child(GameObject parent, string name)
    {
        var child = new GameObject(name) { layer = parent.layer };
        child.transform.SetParent(parent.transform, false);
        return child;
    }

    static MeshRenderer Render(GameObject part, Mesh mesh, Material material)
    {
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    // WearNTear reads the snow renderer even without graphics. Only displace
    // the shell vertically, and hide it with the closed lid while in use.
    static MeshRenderer Snow(GameObject lid)
    {
        const int cols = 12, rows = 8;
        var vertices = new Vector3[(cols+1)*(rows+1)];
        var faces = new int[cols*rows*6];
        int next = 0;
        for (int z = 0; z <= rows; z++)
        for (int x = 0; x <= cols; x++)
        {
            int i = z*(cols+1)+x;
            float u = 2f*x/cols-1, v = 2f*z/rows-1;
            float edge = Mathf.Min(1, 4*(1-u*u), 3*(1-v*v));
            vertices[i] = new Vector3(.893f*u*(1-.023f*v*v),
                edge*(.117f+.063f*Mathf.PerlinNoise(x*.55f, z*.55f)), .456f*v*(1-.042f*u*u));
            if (x == cols || z == rows) continue;
            int j = i+cols+1;
            faces[next++] = i; faces[next++] = j; faces[next++] = i+1;
            faces[next++] = j; faces[next++] = j+1; faces[next++] = i+1;
        }
        var mesh = new Mesh { name = "Snow", vertices = vertices, triangles = faces };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        var cap = Child(lid, "Snow");
        cap.layer = 0;
        cap.SetActive(false);
        cap.transform.localPosition = Vector3.up*1.018f;
        return Render(cap, Save(mesh, "Snow.asset"), MaterialFor("Snow", "Snow"));
    }

    static void AddPrefab(GameObject root, bool server, Dictionary<string,string> assets)
    {
        string path = Folder + (server ? "Server/" : "") + root.name + ".prefab";
        if (!PrefabUtility.SaveAsPrefabAsset(root, path)) throw new IOException(path);
        assets.Add(root.name.ToLowerInvariant() + (server ? "_server" : ""), path);
    }

    static void Icebox(GameObject root, GameObject model, Material steel, Sprite icon, Dictionary<string,string> assets)
    {
        root.layer = 10;
        var view = root.AddComponent<ZNetView>();
        view.m_persistent = true;
        view.m_type = ZDO.ObjectType.Solid;
        var group = Child(root, "New");
        var body = Child(group, "ironchest");
        var closed = Child(group, "ironchesttop_closed");
        var open = Child(group, "ironchesttop_open");
        body.tag = closed.tag = open.tag = "leaky";
        var hull = body.AddComponent<MeshCollider>();
        hull.convex = true;
        hull.sharedMesh = ReadMesh(model, "Envelope", new Vector3(1.837f, 1.0693f, .9522f));
        open.SetActive(false);
        open.transform.localRotation = Quaternion.Euler(-33.192f, 0, 0);
        var pivot = new Vector3(0, .875f, -.448f);
        open.transform.localPosition = pivot - open.transform.localRotation * pivot;
        steel.SetVector("_Hinge", pivot);
        var storage = root.AddComponent<Container>();
        storage.m_name = "$finedining_icebox";
        storage.m_width = 8;
        storage.m_height = 4;
        storage.m_privacy = Container.PrivacySetting.Public;
        storage.m_checkGuardStone = true;
        storage.m_defaultItems.m_dropMax = 4;
        storage.m_closed = closed;
        storage.m_open = open;
        var piece = root.AddComponent<Piece>();
        piece.m_name = storage.m_name;
        piece.m_description = "$finedining_icebox_description";
        piece.m_category = Piece.PieceCategory.Misc;
        piece.m_usage = Piece.UsageTagFlags.Furniture | Piece.UsageTagFlags.Storage;
        piece.m_primaryTarget = piece.m_randomTarget = piece.m_targetNonPlayerBuilt = true;
        piece.m_noInWater = piece.m_notOnTiltingSurface = piece.m_noClipping = true;
        piece.m_canRotate = piece.m_canBeRemoved = true;
        piece.m_enabled = false;
        piece.m_icon = icon;
        var wear = root.AddComponent<WearNTear>();
        wear.m_new = wear.m_worn = wear.m_broken = group;
        wear.m_snow = Snow(closed);
        wear.m_health = 1000;
        wear.m_materialType = WearNTear.MaterialType.Wood;
        wear.m_supports = false;
        wear.m_staticPosition = wear.m_autoCreateFragments = true;
        wear.m_noRoofWear = wear.m_noSupportWear = wear.m_triggerPrivateArea = wear.m_burnable = true;
        const HitData.DamageModifier resist = HitData.DamageModifier.Resistant;
        wear.m_damages = new HitData.DamageModifiers {
            m_blunt = resist, m_slash = resist, m_pierce = resist, m_chop = resist,
            m_pickaxe = resist, m_fire = resist, m_frost = resist,
            m_poison = HitData.DamageModifier.Immune, m_spirit = HitData.DamageModifier.Immune
        };
        AddPrefab(root, true, assets);
        var lid = ReadMesh(model, "Lid", new Vector3(1.802f, .1855f, .946f));
        Render(body, ReadMesh(model, "Body", new Vector3(1.818f, .879f, .944f)), steel);
        Render(closed, lid, steel);
        Render(open, lid, steel);
        ColdMist(group);
        AddPrefab(root, false, assets);
    }

    static Texture2D CrystalFlow()
    {
        // Same UVs and bottom-up row order as the Blender atlas. All four
        // channels carry linear data, including the timing in alpha.
        const int side = 512;
        var data = File.ReadAllBytes("Art/Icebox-Flow.rgba");
        if (data.Length != side * side * 4) throw new InvalidDataException("Icebox flow atlas size");
        var texture = new Texture2D(side, side, TextureFormat.RGBA32, true, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        texture.SetPixelData(data, 0);
        texture.Apply(true, true);
        return Save(texture, "Icebox-Flow.asset");
    }

    static Texture2D MistNoise()
    {
        // A small seamless noise field shared by the entire box. Bake once in the editor.
        const int side = 128;
        var pixels = new byte[side * side];
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            float u = x / (float)side, v = y / (float)side;
            float noise = 0, weight = .5f;
            for (int scale = 5; scale <= 40; scale *= 2)
            {
                float a = 60 + u * scale, b = 76 + v * scale;
                float row = Mathf.Lerp(Mathf.PerlinNoise(a,b), Mathf.PerlinNoise(a-scale,b), u);
                float next = Mathf.Lerp(Mathf.PerlinNoise(a,b-scale), Mathf.PerlinNoise(a-scale,b-scale), u);
                noise += (Mathf.Lerp(row,next,v) - .5f) * weight;
                weight *= .55f;
            }
            pixels[y*side+x] = (byte)(255 * Mathf.Clamp01(.5f + noise * 2.2f));
        }
        var texture = new Texture2D(side, side, TextureFormat.R8, true, true) { wrapMode = TextureWrapMode.Repeat };
        texture.SetPixelData(pixels, 0);
        texture.Apply(true, true);
        return Save(texture, "MistNoise.asset");
    }

    static void ColdMist(GameObject group)
    {
        var material = MaterialFor("ColdMist", "ColdMist");
        material.mainTexture = MistNoise();
        var mist = Child(group, "ColdMist");
        mist.transform.localPosition = new Vector3(0,.876f,0);
        // One-shot breath, low pool and three outward, gently falling curtains.
        Plume(mist, 10, 7, 1.34f, .47f, .79f, 1.08f);
        Plume(Child(mist, "Breath"), 8, 0, 1.32f, .45f, .73f, .99f);
        Spill("Front", 0, .48f, 0, 1.46f, 12, 8);
        Spill("Left", -.921f, .03f, -90, .71f, 5, 3.4f);
        Spill("Right", .921f, .03f, 90, .71f, 5, 3.4f);

        void Spill(string name, float x, float z, float yaw, float width, int budget, float rate)
        {
            var rim = Child(mist, name);
            rim.transform.localPosition = new Vector3(x,.025f,z);
            rim.transform.localRotation = Quaternion.Euler(0,yaw,0);
            Plume(rim, budget, rate, width, 0, .42f, .7f, true);
        }

        void Plume(GameObject go, int budget, float rate, float width, float depth,
            float minSize, float maxSize, bool spill = false)
        {
            bool burst = rate == 0;
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.playOnAwake = false;
            main.loop = !burst;
            main.duration = 1.7f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.15f, 1.65f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            main.startRotation = new ParticleSystem.MinMaxCurve(-.2f,.2f);
            float opacity = burst ? .72f : spill ? .46f : .52f;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(.64f,.84f,.96f,opacity*.83f), new Color(.89f,.98f,1,opacity));
            main.maxParticles = budget;
            main.gravityModifier = spill ? .051f : 0;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = system.emission;
            emission.rateOverTime = rate;
            if (burst) emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)budget) });
            var shape = system.shape;
            shape.enabled = true;
            if (spill)
            {
                // Walk each rim so the flow covers the lip even with few particles.
                shape.shapeType = ParticleSystemShapeType.SingleSidedEdge;
                shape.radius = width * .5f;
                shape.radiusMode = ParticleSystemShapeMultiModeValue.Loop;
                shape.radiusSpeed = rate * .382f;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(width,.045f,depth);
            }
            var flow = system.velocityOverLifetime;
            flow.enabled = true;
            flow.space = ParticleSystemSimulationSpace.Local;
            flow.x = new ParticleSystem.MinMaxCurve(-.07f,.07f);
            flow.y = burst ? new ParticleSystem.MinMaxCurve(.19f,.33f) : new ParticleSystem.MinMaxCurve(.025f,.08f);
            flow.z = spill ? new ParticleSystem.MinMaxCurve(.12f,.2f) : new ParticleSystem.MinMaxCurve(-.04f,.12f);
            var grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.separateAxes = true;
            grow.x = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,.8f,1,1.4f));
            grow.y = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,.48f,1,spill ? 2.15f : burst ? 1.25f : .72f));
            grow.z = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,1,1,1));
            var roll = system.rotationOverLifetime;
            roll.enabled = true;
            roll.z = new ParticleSystem.MinMaxCurve(-.24f,.24f);
            var fade = system.colorOverLifetime;
            var tint = new Gradient();
            tint.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
                new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(1,burst ? .1f : .18f),
                    new GradientAlphaKey(.78f,.52f), new GradientAlphaKey(0,1) });
            fade.enabled = true;
            fade.color = tint;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            // Keep a little distance from the wall at oblique camera angles.
            if (spill) renderer.pivot = new Vector3(0,0,.28f);
            renderer.maxParticleSize = .7f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }

    static void Glint(GameObject root, Material material)
    {
        var system = root.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.startLifetime = 2;
        main.startSpeed = 0;
        main.startSize = new ParticleSystem.MinMaxCurve(.3f, .5f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1,.61f,.33f), new Color(1,.91f,.41f));
        main.maxParticles = 4;
        main.cullingMode = ParticleSystemCullingMode.Pause;
        var emission = system.emission;
        emission.rateOverTime = 1;
        var shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = .25f;
        shape.position = Vector3.up * .15f;
        var rise = system.velocityOverLifetime;
        rise.enabled = true;
        rise.space = ParticleSystemSimulationSpace.World;
        rise.y = .125f;
        var fade = system.colorOverLifetime;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white,0), new GradientColorKey(Color.white,1) },
            new[] { new GradientAlphaKey(0,0), new GradientAlphaKey(1,.4f), new GradientAlphaKey(0,1) });
        fade.enabled = true;
        fade.color = gradient;
        var renderer = root.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    static void Drop(GameObject root, GameObject model, string name, Material paint, Material glint,
        Dictionary<string,string> assets)
    {
        root.layer = 12;
        var body = root.AddComponent<Rigidbody>();
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        bool food = name == "RottenFood";
        // Preserve the attach child only on the food that supported stands.
        var part = food ? Child(Child(root, "attach"), "loaf") : Child(root, "model");
        var box = part.AddComponent<BoxCollider>();
        if (food)
        {
            part.transform.localRotation = Quaternion.Euler(0, 90, 0);
            box.center = new Vector3(.002865f, .101183f, .001093f);
            box.size = new Vector3(.520453f, .194366f, .385956f);
        }
        else
        {
            box.center = new Vector3(.01015f, .17037f, .02524f);
            box.size = new Vector3(.45075f, .32783f, .41393f);
        }
        AddPrefab(root, true, assets);
        var size = food ? new Vector3(.493f,.325f,.374f) : new Vector3(.44f,.352f,.372f);
        Render(part, ReadMesh(model, name, size), paint);
        Glint(root, glint);
        AddPrefab(root, false, assets);
    }

    static void Verify(AssetBundle bundle)
    {
        foreach (var id in new[] { "finedining_icebox", "finedining_rottenproduce", "finedining_rottenfood" })
        {
            var client = bundle.LoadAsset<GameObject>(id);
            var server = bundle.LoadAsset<GameObject>(id + "_server");
            var icon = bundle.LoadAsset<Sprite>(id + "_icon");
            if (!client || !server || client.name != server.name || client.name.ToLowerInvariant() != id ||
                !icon || icon.rect.width != 128 || icon.rect.height != 128) throw new InvalidDataException(id);
            foreach (var go in new[] { client, server })
            {
                var parts = go.GetComponentsInChildren<MeshRenderer>(true);
                if (go.GetComponentsInChildren<Component>(true).Any(c => !c) ||
                    go.GetComponentsInChildren<Collider>(true).Length != 1 ||
                    parts.Any(p => !p.sharedMaterial || !p.sharedMaterial.shader || !p.GetComponent<MeshFilter>().sharedMesh))
                    throw new InvalidDataException("Broken component in " + id);
                if (id == "finedining_icebox")
                {
                    var wear = go.GetComponent<WearNTear>();
                    var container = go.GetComponent<Container>();
                    var piece = go.GetComponent<Piece>();
                    var view = go.GetComponent<ZNetView>();
                    if (!view.m_persistent || view.m_type != ZDO.ObjectType.Solid || !container.m_checkGuardStone ||
                        !container.m_closed.activeSelf || container.m_open.activeSelf || piece.m_enabled ||
                        piece.m_icon != icon || !wear.m_snow || !go.GetComponentInChildren<MeshCollider>().convex ||
                        !go.GetComponentInChildren<MeshCollider>().sharedMesh.isReadable ||
                        parts.Length != (go == client ? 4 : 1)) throw new InvalidDataException("Icebox contract");
                    if (go == client)
                    {
                        var steel = container.m_closed.GetComponent<MeshRenderer>().sharedMaterial;
                        var flow = steel.GetTexture("_Flow") as Texture2D;
                        if (!steel.IsKeywordEnabled("_ICEBOX") || !flow || flow.format != TextureFormat.RGBA32 ||
                            flow.mipmapCount <= 1 || flow.isDataSRGB || flow.isReadable ||
                            parts.Any(p => p != wear.m_snow && p.sharedMaterial != steel))
                            throw new InvalidDataException("Icebox crystal flow");
                    }
                    var mist = go.GetComponentsInChildren<ParticleSystem>(true);
                    if (mist.Length != (go == client ? 5 : 0) || mist.Sum(p => p.main.maxParticles) > 40 ||
                        mist.Any(p => p.main.playOnAwake || !p.GetComponent<ParticleSystemRenderer>().sharedMaterial.mainTexture) ||
                        (go == client && (!go.transform.Find("New/ColdMist").GetComponent<ParticleSystem>() ||
                            mist.Count(p => !p.main.loop) != 1)))
                        throw new InvalidDataException("Icebox cold mist");
                }
                else if (!go.GetComponent<Rigidbody>() || !go.GetComponentInChildren<BoxCollider>() ||
                    go.GetComponent<ItemDrop>() || go.GetComponent<ZNetView>() || go.GetComponent<ZSyncTransform>() ||
                    (bool)go.transform.Find("attach") != (id == "finedining_rottenfood") ||
                    (bool)go.GetComponent<ParticleSystem>() != (go == client) || parts.Length != (go == client ? 1 : 0))
                    throw new InvalidDataException("Drop contract for " + id);
            }
        }
    }

    public static void Run()
    {
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
        PlayerSettings.SetGraphicsAPIs(target, new[] {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });
        if (!AssetDatabase.IsValidFolder(Folder + "Server")) AssetDatabase.CreateFolder("Assets/FineDining", "Server");
        var assets = new Dictionary<string,string>();
        var glint = MaterialFor("Glint", "Glint");
        foreach (var name in new[] { "Icebox", "RottenProduce", "RottenFood" })
        {
            var root = new GameObject("FineDining_" + name);
            var icon = Texture(name + "-Icon", true);
            assets.Add(root.name.ToLowerInvariant() + "_icon", icon);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + name + ".fbx");
            var paint = MaterialFor(name, "ColdStore");
            paint.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture(name, false));
            if (name == "Icebox")
            {
                paint.EnableKeyword("_ICEBOX");
                paint.SetTexture("_Flow", CrystalFlow());
                Icebox(root, model, paint, AssetDatabase.LoadAssetAtPath<Sprite>(icon), assets);
            }
            else Drop(root, model, name, paint, glint, assets);
            Object.DestroyImmediate(root);
        }
        var bundle = new AssetBundleBuild {
            assetBundleName = Bundle,
            assetNames = assets.Values.ToArray(),
            addressableNames = assets.Keys.ToArray()
        };
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Output");
        var manifest = BuildPipeline.BuildAssetBundles("Output", new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, target);
        if (!manifest || manifest.GetAllDependencies(Bundle).Length != 0) throw new IOException("Bundle build failed");
        var test = AssetBundle.LoadFromFile(Path.GetFullPath("Output/" + Bundle));
        if (!test) throw new IOException(Bundle);
        try { Verify(test); }
        finally { test.Unload(true); }
        Debug.Log("Verified FineDining content");
    }
}
