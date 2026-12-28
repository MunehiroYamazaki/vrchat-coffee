#if UNITY_EDITOR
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
                if (mf.name == "BeanBag_BeanBed") FlipDownFacing(mf);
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
                mat.SetTexture("_MainTex", Tex(m.tex + "_BaseColor"));
                var ms = Tex(m.tex + "_MetallicSmoothness");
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
