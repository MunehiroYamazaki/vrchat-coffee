#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace VRChatCoffee
{
    /// <summary>Coffee.fbx のインポート設定を自動で適用する</summary>
    public class CoffeeModelPostprocessor : AssetPostprocessor
    {
        static bool IsTarget(string path) => path.Replace('\\', '/').EndsWith(CoffeeSetup.Root + "/Models/Coffee.fbx");

        void OnPreprocessModel()
        {
            if (!IsTarget(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;          // Blender軸 → Unity軸 (ルートの-90°回転を除去)
            mi.importBlendShapes = true;            // 液面のシェイプキー
            mi.importVisibility = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.isReadable = false;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
        }

        // 豆袋の口の豆（平面）は Blender 側で面が下向きに書き出されていて、上から見ると裏面で消える。
        // 面の向きを上向きに反転する
        void OnPostprocessModel(GameObject root)
        {
            if (!IsTarget(assetPath)) return;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == "BeanBag_BeanBed") FlipDownFacing(mf);
                if (mf.name == "Grinder_Bowl") MakeDoubleSided(mf.sharedMesh);
            }
        }

        // グラインダーの皿は外側の面しかなく、中をのぞくと向こうが透ける。裏向きの面を足して両面にする
        static void MakeDoubleSided(Mesh mesh)
        {
            int n = mesh.vertexCount;
            var verts = new List<Vector3>(mesh.vertices);
            var normals = new List<Vector3>(mesh.normals);
            var uv = new List<Vector2>(mesh.uv);
            var uv2 = new List<Vector2>(mesh.uv2);
            var tan = new List<Vector4>(mesh.tangents);
            var subs = new List<int[]>();
            for (int s = 0; s < mesh.subMeshCount; s++) subs.Add(mesh.GetTriangles(s));

            for (int i = 0; i < n; i++)
            {
                verts.Add(verts[i]);
                normals.Add(-normals[i]);
                if (uv.Count >= n && uv.Count > i) uv.Add(uv[i]);
                if (uv2.Count >= n && uv2.Count > i) uv2.Add(uv2[i]);
                if (tan.Count >= n && tan.Count > i) { var t = tan[i]; t.w = -t.w; tan.Add(t); }
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            if (uv.Count == verts.Count) mesh.SetUVs(0, uv);
            if (uv2.Count == verts.Count) mesh.SetUVs(1, uv2);
            if (tan.Count == verts.Count) mesh.SetTangents(tan);
            for (int s = 0; s < subs.Count; s++)
            {
                var src = subs[s];
                var tri = new List<int>(src);
                for (int i = 0; i < src.Length; i += 3) { tri.Add(src[i] + n); tri.Add(src[i + 2] + n); tri.Add(src[i + 1] + n); }
                mesh.SetTriangles(tri, s);
            }
        }

        static void FlipDownFacing(MeshFilter mf)
        {
            var mesh = mf.sharedMesh;
            var n = mesh.normals;
            var sum = Vector3.zero;
            foreach (var v in n) sum += mf.transform.TransformDirection(v);
            if (sum.y >= 0f) return; // すでに上向き
            for (int i = 0; i < n.Length; i++) n[i] = -n[i];
            mesh.normals = n;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tri = mesh.GetTriangles(s);
                for (int i = 0; i < tri.Length; i += 3) { var t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
                mesh.SetTriangles(tri, s);
            }
            if (mesh.tangents.Length == n.Length) mesh.RecalculateTangents();
        }

        /// <summary>法線マップ / メタリックマップを正しい形式で読み込む</summary>
        void OnPreprocessTexture()
        {
            var p = assetPath.Replace('\\', '/');
            if (!p.StartsWith(CoffeeSetup.Root + "/Textures/")) return;
            var ti = (TextureImporter)assetImporter;
            if (p.EndsWith("_Normal.png")) ti.textureType = TextureImporterType.NormalMap;
            else if (p.EndsWith("_MetallicSmoothness.png"))
            {
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!IsTarget(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips.Length == 0) return;
            clips[0].name = CoffeeSetup.ClipName;
            clips[0].loopTime = false;
            mi.clipAnimations = new[] { clips[0] };
        }
    }

    public static class CoffeeSetup
    {
        public const string Root = "Assets/VRChatCoffee";
        public const string ClipName = "CoffeeBrew";
        const string ModelPath = Root + "/Models/Coffee.fbx";
        const string MatDir = Root + "/Materials";
        const string TexDir = Root + "/Textures";
        const string AnimDir = Root + "/Animations";
        const string PrefabPath = Root + "/Prefabs/Coffee.prefab";

        // name, color(sRGB), metallic, roughness, alpha, texture
        static readonly (string name, Color col, float met, float rough, float alpha, string tex)[] Mats =
        {
            ("M_BeanBed",      new Color(0.80f, 0.80f, 0.80f), 0f, 0.40f, 1f,    "T_BeanBed"),
            ("M_Beans",        new Color(1f, 1f, 1f),          0f, 0.32f, 1f,    "T_CoffeeBean"),
            ("M_BrewWater",    new Color(0.16f, 0.07f, 0.03f), 0f, 0.08f, 0.90f, null),
            ("M_BlackPlastic", new Color(0.02f, 0.02f, 0.02f), 0f, 0.40f, 1f,    null), // リセットボタンで使用
            ("M_Mug",          new Color(1f, 1f, 1f),          0f, 0.15f, 1f,    "mug_tex"),
            ("M_Coffee",       new Color(0.12f, 0.05f, 0.02f), 0f, 0.10f, 0.92f, null),
            ("M_Counter",      new Color(0.55f, 0.38f, 0.22f), 0f, 0.70f, 1f,    null),
            ("M_Grounds",      new Color(1f, 1f, 1f),          0f, 0.95f, 1f,    "T_Grounds"),
            ("M_Kraft",        new Color(0.60f, 0.43f, 0.26f), 0f, 0.85f, 1f,    null),
            ("M_Steel",        new Color(0.80f, 0.80f, 0.82f), 1f, 0.15f, 1f,    null),
        };

        // PBRテクスチャ一式を使うマテリアル: 名前, テクスチャ接頭辞
        // {tex}_BaseColor / {tex}_MetallicSmoothness (R=Metallic, G=AO, A=Smoothness) / {tex}_Normal
        static readonly (string name, string tex, bool transparent)[] PbrMats =
        {
            ("M_Kettle",       "T_Kettle",  false),
            ("M_Grinder",      "T_Grinder", false),
            ("M_Ceramic",      "T_Dripper", false),
            ("M_FilterPaper",  "T_Dripper", false),
            ("M_Glass",        "T_Server",  true),   // 透明度は BaseColor のアルファ
            ("M_ServerPlastic","T_Server",  false),
            ("M_BeanBag",      "T_BeanBag", false),
        };

        [MenuItem("Tools/VRChat Coffee/Setup (Materials + Animator + Prefab)")]
        public static void Setup()
        {
            foreach (var d in new[] { MatDir, AnimDir, Path.GetDirectoryName(PrefabPath) })
                Directory.CreateDirectory(d);

            var importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (importer == null) { Debug.LogError("[VRChatCoffee] Coffee.fbx が見つからない: " + ModelPath); return; }

            // 1) マテリアル作成 & FBXの埋め込みマテリアルをリマップ
            var standard = Shader.Find("Standard");
            foreach (var m in Mats)
            {
                var path = $"{MatDir}/{m.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(standard); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = standard;
                var c = m.col; c.a = m.alpha;
                mat.SetColor("_Color", c);
                mat.SetFloat("_Metallic", m.met);
                mat.SetFloat("_Glossiness", 1f - m.rough);
                if (m.tex != null)
                    mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{m.tex}.png"));
                if (m.alpha < 1f) SetTransparent(mat); else SetOpaque(mat);
                // マグは Blender で Background（ライトの影響なし）＋陰影を焼き込んだテクスチャなので、Unity でも Unlit にする
                if (m.name == "M_Mug") mat.shader = Shader.Find("Unlit/Texture");
                EditorUtility.SetDirty(mat);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            }
            foreach (var m in PbrMats)
            {
                var path = $"{MatDir}/{m.name}.mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(standard); AssetDatabase.CreateAsset(mat, path); }
                mat.shader = standard;
                mat.SetColor("_Color", Color.white);
                // ケトルとグラインダーの金属は、くすんだ使い古しの質感にしたテクスチャを作って使う
                var tex = m.tex;
                if (tex == "T_Kettle" || tex == "T_Grinder") tex = MakeWornTextures(tex);
                mat.SetTexture("_MainTex", Tex(tex + "_BaseColor"));
                var ms = Tex(tex + "_MetallicSmoothness");
                mat.SetTexture("_MetallicGlossMap", ms);
                mat.SetFloat("_GlossMapScale", 1f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f);
                mat.EnableKeyword("_METALLICGLOSSMAP");
                mat.SetTexture("_OcclusionMap", ms);
                mat.SetFloat("_OcclusionStrength", 0.7f);
                mat.SetTexture("_BumpMap", Tex(m.tex + "_Normal"));
                mat.SetFloat("_BumpScale", 1f);
                mat.EnableKeyword("_NORMALMAP");
                if (m.transparent) SetTransparent(mat); else SetOpaque(mat);
                EditorUtility.SetDirty(mat);
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            }
            // スプーン(M_Steel)も同じく、くすんだ古い金属にする
            var steel = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/M_Steel.mat");
            steel.SetColor("_Color", new Color(0.46f, 0.44f, 0.40f));
            steel.SetFloat("_Metallic", 0.6f);
            steel.SetFloat("_Glossiness", 0.28f);
            EditorUtility.SetDirty(steel);
            importer.SaveAndReimport();

            // 2) Animator Controller
            AnimationClip clip = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is AnimationClip ac && !ac.name.StartsWith("__preview__")) { clip = ac; break; }

            var ctrlPath = $"{AnimDir}/Coffee.controller";
            AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            if (clip != null)
            {
                var sm = ctrl.layers[0].stateMachine;
                var idle = sm.AddState("Idle");                 // 初期状態(何もしない)
                var brew = sm.AddState(ClipName);
                brew.motion = clip;
                sm.defaultState = idle;
                ctrl.AddParameter("Brew", AnimatorControllerParameterType.Trigger);
                var t = idle.AddTransition(brew);
                t.AddCondition(AnimatorConditionMode.If, 0, "Brew");
                t.hasExitTime = false; t.duration = 0f;
                var back = brew.AddTransition(idle);
                back.hasExitTime = true; back.exitTime = 1f; back.duration = 0f;
                // 自動再生したい場合は defaultState を brew にする
                // sm.defaultState = brew;
            }
            else Debug.LogWarning("[VRChatCoffee] アニメーションクリップが見つからなかった");

            // 3) Prefab
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            var anim = go.GetComponent<Animator>(); if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            Object.DestroyImmediate(go);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Debug.Log("[VRChatCoffee] セットアップ完了 → " + PrefabPath);
        }

        /// <summary>
        /// 元のテクスチャは変えずに、金属の部分だけを使い古した感じにしたコピーを作る。
        /// 色を暗くくすませ、まだらな曇りを足し、ツヤを大きく落とす。木や陶器以外の非金属はそのまま。
        /// </summary>
        static string MakeWornTextures(string src)
        {
            var baseTex = LoadPng($"{TexDir}/{src}_BaseColor.png");
            var msTex = LoadPng($"{TexDir}/{src}_MetallicSmoothness.png");
            int w = baseTex.width, h = baseTex.height;
            var col = baseTex.GetPixels();
            var ms = msTex.GetPixels();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float u = (float)x / w, v = (float)y / h;
                var m = ms[y * msTex.height / h * msTex.width + x * msTex.width / w];
                float metal = m.r;
                float blotch = Mathf.PerlinNoise(u * 14f, v * 14f) * 0.65f + Mathf.PerlinNoise(u * 70f, v * 70f) * 0.35f;
                float tarnish = Mathf.SmoothStep(0f, 1f, (blotch - 0.35f) * 2.2f);
                var c = col[i];
                var dull = new Color(c.r * 0.60f, c.g * 0.57f, c.b * 0.52f, c.a);
                dull = Color.Lerp(dull, new Color(dull.r * 0.85f, dull.g * 0.82f, dull.b * 0.75f, c.a), tarnish);
                col[i] = Color.Lerp(c, dull, metal);
                m.a *= Mathf.Lerp(1f, Mathf.Lerp(0.45f, 0.28f, tarnish), metal);
                m.r = metal * 0.7f;
                ms[y * msTex.height / h * msTex.width + x * msTex.width / w] = m;
            }
            var name = src + "_Worn";
            SavePng($"{TexDir}/{name}_BaseColor.png", w, h, col);
            SavePng($"{TexDir}/{name}_MetallicSmoothness.png", msTex.width, msTex.height, ms);
            Object.DestroyImmediate(baseTex);
            Object.DestroyImmediate(msTex);
            return name;
        }

        static Texture2D LoadPng(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        static void SavePng(string path, int w, int h, Color[] px)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            t.SetPixels(px);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{n}.png");

        static void SetOpaque(Material m)
        {
            m.SetFloat("_Mode", 0);
            m.SetOverrideTag("RenderType", "");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = -1;
        }

        static void SetTransparent(Material m)
        {
            m.SetFloat("_Mode", 3); // Transparent (反射を残すタイプ)
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
#endif
