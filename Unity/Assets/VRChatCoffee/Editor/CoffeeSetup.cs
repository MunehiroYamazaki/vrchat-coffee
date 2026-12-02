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
            ("M_BlackPlastic", new Color(0.02f, 0.02f, 0.02f), 0f, 0.40f, 1f,    null),
            ("M_BrewWater",    new Color(0.16f, 0.07f, 0.03f), 0f, 0.08f, 0.90f, null),
            ("M_Ceramic",      new Color(0.92f, 0.92f, 0.90f), 0f, 0.15f, 1f,    null),
            ("Material",       new Color(1f, 1f, 1f),          0f, 0.85f, 1f,    "fukuro_tex"), // 豆袋（Blender側のマテリアル名が "Material"）
            ("M_Mug",          new Color(1f, 1f, 1f),          0f, 0.15f, 1f,    "mug_tex"),
            ("M_Coffee",       new Color(0.12f, 0.05f, 0.02f), 0f, 0.10f, 0.92f, null),
            ("M_Counter",      new Color(0.55f, 0.38f, 0.22f), 0f, 0.70f, 1f,    null),
            ("M_FilterPaper",  new Color(0.78f, 0.60f, 0.38f), 0f, 0.80f, 1f,    null),
            ("M_Glass",        new Color(0.85f, 0.90f, 0.92f), 0f, 0.05f, 0.25f, null),
            ("M_Grounds",      new Color(1f, 1f, 1f),          0f, 0.95f, 1f,    "T_Grounds"),
            ("M_Kraft",        new Color(0.60f, 0.43f, 0.26f), 0f, 0.85f, 1f,    null),
            ("M_Steel",        new Color(0.80f, 0.80f, 0.82f), 1f, 0.15f, 1f,    null),
            ("M_Wood",         new Color(0.33f, 0.15f, 0.06f), 0f, 0.45f, 1f,    null),
            ("M_WoodLight",    new Color(0.70f, 0.50f, 0.30f), 0f, 0.60f, 1f,    null),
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
