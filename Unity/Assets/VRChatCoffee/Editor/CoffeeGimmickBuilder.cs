#if UNITY_EDITOR
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace VRChatCoffee
{
    /// <summary>
    /// Coffee.prefab（CoffeeSetup で作ったもの）からギミック付きの CoffeeGimmick.prefab を作る。
    /// 触るのはこのプレハブの中だけ。シーンやプロジェクト設定は変更しない。
    /// </summary>
    public static class CoffeeGimmickBuilder
    {
        const string Root = CoffeeSetup.Root;
        const string SrcPrefab = Root + "/Prefabs/Coffee.prefab";
        const string OutPrefab = Root + "/Prefabs/CoffeeGimmick.prefab";
        const int PickupLayer = 13;   // VRChat標準の Pickup レイヤー
        const int DefaultLayer = 0;

        static readonly string[] Scripts =
            { "CoffeeStation", "CoffeeGrindButton", "CoffeeParticleTarget", "CoffeeMug", "CoffeeResetButton" };

        [MenuItem("Tools/VRChat Coffee/Build Gimmick Prefab")]
        public static void Build()
        {
            if (!EnsureProgramAssets()) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab) == null) CoffeeSetup.Setup();

            var src = AssetDatabase.LoadAssetAtPath<GameObject>(SrcPrefab);
            var root = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = "CoffeeGimmick";
            try { BuildInto(root); PrefabUtility.SaveAsPrefabAsset(root, OutPrefab); }
            finally { Object.DestroyImmediate(root); }
            AssetDatabase.SaveAssets();
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(OutPrefab);
            Debug.Log("[VRChatCoffee] ギミック付きプレハブを作成 → " + OutPrefab);
        }

        static bool EnsureProgramAssets()
        {
            bool created = false;
            foreach (var s in Scripts)
            {
                var cs = $"{Root}/Scripts/{s}.cs";
                var asset = $"{Root}/Scripts/{s}.asset";
                if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(asset) != null) continue;
                var p = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                p.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(cs);
                AssetDatabase.CreateAsset(p, asset);
                created = true;
            }
            if (created)
            {
                AssetDatabase.SaveAssets();
                UdonSharpProgramAsset.CompileAllCsPrograms(true);
            }
            return true;
        }

        static Transform F(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

        static void BuildInto(GameObject root)
        {
            // 元のアニメーション（一連の流れを1本にしたもの）は使わない。各部はUdonで動かす
            var anim = root.GetComponent<Animator>();
            if (anim) Object.DestroyImmediate(anim);

            var station = UdonSharpUndo.AddComponent<CoffeeStation>(root);

            // ---- 持てる道具 ----
            station.scoop = MakePickup(F(root, "Scoop"), null, "スプーン");
            station.drawer = MakePickup(F(root, "GrinderDrawer"), null, "ドロワー");
            station.kettle = MakePickup(F(root, "Kettle"), new[] { "Kettle_Body", "Kettle_Handle", "Kettle_Lid", "Kettle_Knob" }, "ケトル");
            station.server = MakePickup(F(root, "Server"), new[] { "Server_Glass", "Server_Handle", "Server_Lid" }, "サーバー");
            station.mug = MakePickup(F(root, "Mug"), new[] { "Mug_Body", "Mug_Handle" }, "マグカップ");
            station.mug.UseText = "飲む";
            station.server.pickupable = false;
            station.drawer.pickupable = false;   // 粉がたまるまで持てない

            // ---- 基準点 ----
            station.scoopBowl = F(root, "Scoop_Bowl");
            station.beanBagTouch = F(root, "BeanBag_TouchArea");
            station.grinderBowlTouch = F(root, "Grinder_BowlTouchArea");
            station.drawerCenter = F(root, "Drawer_Bottom");
            station.dripperTouch = F(root, "Dripper_TouchArea");
            station.touchRadius = 0.09f;

            // ---- 表示 ----
            station.scoopBeans = F(root, "Scoop_Beans");
            station.grinderBeans = F(root, "Grinder_Beans");
            station.grinderStream = F(root, "Grinder_GroundsStream");
            station.grinderCrank = F(root, "Grinder_Crank");
            station.drawerGrounds = F(root, "Drawer_Grounds");
            station.dripperGrounds = F(root, "Dripper_Grounds");
            station.dripperWater = F(root, "Dripper_Water");
            station.dripStream = F(root, "Dripper_DripStream");
            station.serverCoffee = F(root, "Server_Coffee");
            station.mugCoffee = F(root, "Mug_Coffee");
            station.kettleUpLocal = station.kettle.transform.InverseTransformDirection(root.transform.up);
            station.serverUpLocal = station.server.transform.InverseTransformDirection(root.transform.up);
            var tools = new[] { station.scoop, station.drawer, station.kettle, station.server, station.mug };
            station.restPos = tools.Select(x => x.transform.localPosition).ToArray();
            station.restRot = tools.Select(x => x.transform.localRotation).ToArray();
            station.crankAxisLocal = station.grinderCrank.InverseTransformDirection(root.transform.up);
            foreach (var t in new[] { station.scoopBeans, station.grinderBeans, station.grinderStream, station.drawerGrounds,
                                      station.dripperGrounds, station.dripperWater, station.dripStream, station.serverCoffee, station.mugCoffee })
                t.localScale = Vector3.zero;

            // ---- ③ グラインダーのボウル（Use） ----
            var bowl = F(root, "Grinder_BowlTouchArea").gameObject;
            var sc = bowl.AddComponent<SphereCollider>();
            sc.isTrigger = true; sc.enabled = false;   // 豆が入るまで Use できない
            station.grindCollider = sc; sc.radius = 0.07f / Mathf.Max(0.0001f, bowl.transform.lossyScale.x);
            var grind = UdonSharpUndo.AddComponent<CoffeeGrindButton>(bowl);
            grind.station = station;
            grind.InteractionText = "豆を挽く";
            Save(grind);

            // ---- 注ぐパーティクル ----
            station.kettlePour = MakePour(F(root, "Kettle_ParticleEmitter"), F(root, "Kettle_Body"), "WaterPour",
                new Color(0.80f, 0.92f, 1f, 0.55f), 0.0045f, 0.32f);
            station.serverPour = MakePour(F(root, "Server_ParticleEmitter"), F(root, "Server_Glass"), "CoffeePour",
                new Color(0.30f, 0.14f, 0.05f, 0.95f), 0.008f, 0.16f);

            // ---- ⑥ フィルターの当たり判定（水平の薄い板） ----
            var filter = F(root, "Dripper_Filter").GetComponent<Renderer>().bounds;
            var filterTarget = MakeHitBox(F(root, "Dripper"), "FilterHit",
                new Vector3(filter.center.x, filter.max.y - 0.03f, filter.center.z), new Vector3(0.10f, 0.01f, 0.10f));
            var ft = UdonSharpUndo.AddComponent<CoffeeParticleTarget>(filterTarget);
            ft.station = station; ft.source = station.kettlePour; ft.isMug = false;
            Save(ft);

            // ---- ⑩ マグの当たり判定 ----
            // 取っ手が Mug_Body に統合されたので、中心はコーヒー液面の位置を使う
            var mugB = F(root, "Mug_Body").GetComponent<Renderer>().bounds;
            var mugTarget = MakeHitBox(F(root, "Mug"), "MugHit",
                new Vector3(F(root, "Mug_Coffee").position.x, mugB.max.y - 0.015f, F(root, "Mug_Coffee").position.z), new Vector3(0.07f, 0.01f, 0.07f));

            var mugScript = UdonSharpUndo.AddComponent<CoffeeMug>(F(root, "Mug").gameObject);
            mugScript.station = station;
            mugScript.coffeeParticles = station.serverPour;
            Save(mugScript);

            // ---- 音 ----
            station.grindAudio = MakeAudio(F(root, "Grinder").gameObject, "grind", true);
            station.gulpAudio = MakeAudio(F(root, "Mug").gameObject, "gulp", false);

            // ---- リセットボタン（カウンターの右端） ----
            var counter = F(root, "Counter").GetComponent<Renderer>().bounds;
            var btn = MakeResetButton(root.transform,
                new Vector3(counter.max.x - 0.07f, counter.max.y, counter.center.z));
            var rb = UdonSharpUndo.AddComponent<CoffeeResetButton>(btn);
            rb.station = station;
            rb.InteractionText = "リセット（最初に戻す）";
            Save(rb);

            Save(station);
        }

        static GameObject MakeResetButton(Transform parent, Vector3 worldBase)
        {
            var matPath = Root + "/Materials/M_ResetButton.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Standard"));
                mat.SetColor("_Color", new Color(0.85f, 0.12f, 0.1f));
                mat.SetFloat("_Glossiness", 0.6f);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            var baseMat = AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/M_BlackPlastic.mat");

            var holder = new GameObject("ResetButton");
            holder.transform.SetParent(parent, false);
            holder.transform.position = worldBase;
            holder.transform.rotation = Quaternion.identity;

            var b = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // 台座
            b.name = "Base";
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.transform.SetParent(holder.transform, false);
            b.transform.localPosition = new Vector3(0, 0.006f, 0);
            b.transform.localScale = new Vector3(0.07f, 0.006f, 0.07f);
            if (baseMat) b.GetComponent<Renderer>().sharedMaterial = baseMat;

            var top = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // 赤いボタン
            top.name = "Button";
            top.transform.SetParent(holder.transform, false);
            top.transform.localPosition = new Vector3(0, 0.017f, 0);
            top.transform.localScale = new Vector3(0.05f, 0.006f, 0.05f);
            top.GetComponent<Renderer>().sharedMaterial = mat;
            return top;
        }

        static VRCPickup MakePickup(Transform t, string[] colliderParts, string label)
        {
            var go = t.gameObject;
            foreach (var tr in go.GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = PickupLayer;

            var rends = go.GetComponentsInChildren<Renderer>(true)
                .Where(r => colliderParts == null || colliderParts.Contains(r.name)).ToArray();
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);

            var col = go.AddComponent<BoxCollider>();
            col.center = t.InverseTransformPoint(b.center);
            var s = t.InverseTransformVector(b.size);
            col.size = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));

            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;

            var p = go.AddComponent<VRCPickup>();
            p.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
            p.InteractionText = label;
            p.proximity = 0.6f;
            go.AddComponent<VRCObjectSync>();
            return p;
        }

        static GameObject MakeHitBox(Transform parent, string name, Vector3 worldCenter, Vector3 worldSize)
        {
            var go = new GameObject(name);
            go.layer = DefaultLayer;
            go.transform.SetParent(parent, false);
            go.transform.position = worldCenter;
            go.transform.rotation = Quaternion.identity;
            var ls = parent.lossyScale;
            go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
            var bc = go.AddComponent<BoxCollider>();
            bc.size = worldSize;
            return go;
        }

        /// <summary>
        /// 注ぐ液体の流れ。しぶき状の粒ではなく、1本につながった水流に見せる。
        /// ・粒を高い密度で、注ぎ口の向きにほぼ同じ速さ・同じ位置から出す（散らさない）
        /// ・Trails の Ribbon モードで粒どうしを1本の帯につなぐ（粒そのものは描かない）
        /// ・重力で放物線を描き、ワールド空間なので道具を動かすと流れがしなる
        /// ・帯の幅は根元が太く先が細い（落ちるほど加速して細くなる実際の水流と同じ）
        /// </summary>
        static ParticleSystem MakePour(Transform emitter, Transform body, string name, Color color, float width, float speed)
        {
            var go = new GameObject(name);
            go.layer = DefaultLayer;
            go.transform.SetParent(emitter, false);
            // 注ぎ口の向き：本体の中心 → 注ぎ口（水平方向）
            var b = body.GetComponent<Renderer>().bounds.center;
            var dir = Vector3.ProjectOnPlane(emitter.position - b, Vector3.up).normalized;
            go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            var ls = emitter.lossyScale;
            go.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);
            var ps = go.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.loop = true; main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.9f;
            main.startSpeed = speed;
            main.startSize = width;
            main.gravityModifier = 1f;
            main.startColor = color;
            main.maxParticles = 600;

            var em = ps.emission; em.rateOverTime = 240f; em.enabled = false;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 0f; sh.radius = 0.0005f;
            sh.randomDirectionAmount = 0f; sh.randomPositionAmount = 0f;

            var tr = ps.trails;
            tr.enabled = true;
            tr.mode = ParticleSystemTrailMode.Ribbon;
            tr.ribbonCount = 1;
            tr.textureMode = ParticleSystemTrailTextureMode.Stretch;
            tr.sizeAffectsWidth = true;
            tr.inheritParticleColor = true;
            tr.minVertexDistance = 0.004f;
            tr.dieWithParticles = true;
            tr.worldSpace = true;
            tr.splitSubEmitterRibbons = false;

            // 落ちるほど細くなる（根元1.0 → 先0.55）
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.55f)));

            var co = ps.collision;
            co.enabled = true;
            co.type = ParticleSystemCollisionType.World;
            co.mode = ParticleSystemCollisionMode.Collision3D;
            co.collidesWith = 1 << DefaultLayer;   // 道具（Pickupレイヤー）自身には当たらない
            co.sendCollisionMessages = true;
            co.lifetimeLoss = 1f;                  // 当たったらそこで流れが終わる
            co.quality = ParticleSystemCollisionQuality.High;
            co.radiusScale = 1f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = PourMaterial();
            r.renderMode = ParticleSystemRenderMode.None; // 粒は描かない（描くと数珠つなぎの点に見える）
            r.sharedMaterial = mat;
            r.trailMaterial = mat;                 // 帯だけ描く。幅方向にツヤのある液柱テクスチャ
            return ps;
        }

        static Material PourMaterial()
        {
            var path = Root + "/Materials/M_PourStream.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                var src = AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
                m = new Material(src) { name = "M_PourStream" };
                AssetDatabase.CreateAsset(m, path);
            }
            var texPath = Root + "/Textures/T_PourStream.png";
            var ti = (TextureImporter)AssetImporter.GetAtPath(texPath);
            if (ti != null && (ti.wrapMode != TextureWrapMode.Clamp || !ti.alphaIsTransparency))
            {
                ti.wrapMode = TextureWrapMode.Clamp; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
            m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            EditorUtility.SetDirty(m);
            return m;
        }

        static AudioSource MakeAudio(GameObject go, string clip, bool loop)
        {
            var a = go.AddComponent<AudioSource>();
            a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>($"{Root}/Audio/{clip}.wav");
            a.playOnAwake = false; a.loop = loop;
            a.spatialBlend = 1f; a.minDistance = 0.5f; a.maxDistance = 8f; a.volume = 0.7f;
            return a;
        }

        static void Save(UdonSharpBehaviour b)
        {
            UdonSharpEditorUtility.CopyProxyToUdon(b);
            EditorUtility.SetDirty(b);
        }
    }
}
#endif
