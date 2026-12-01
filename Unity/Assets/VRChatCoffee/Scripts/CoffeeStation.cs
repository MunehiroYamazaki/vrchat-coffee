using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace VRChatCoffee
{
    /// <summary>
    /// ハンドドリップの一連の流れをまとめて管理する本体。
    /// 状態は全員に同期する（操作した人がオーナーになって書き込む）。
    /// 時間で進むアニメ（豆挽き・抽出）は開始時刻だけを同期して、各自が同じ進み方で再生する。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class CoffeeStation : UdonSharpBehaviour
    {
        [Header("持てる道具（VRCPickup）")]
        public VRCPickup scoop;
        public VRCPickup drawer;
        public VRCPickup kettle;
        public VRCPickup server;
        public VRCPickup mug;

        [Header("当たり判定の基準点")]
        public Transform scoopBowl;        // スプーンの先
        public Transform beanBagTouch;     // 豆袋の口
        public Transform grinderBowlTouch; // グラインダーのボウル
        public Transform drawerCenter;     // ドロワーの中心
        public Transform dripperTouch;     // ドリッパーの口
        public float touchRadius = 0.08f;

        [Header("表示を切り替えるもの")]
        public Transform scoopBeans;
        public Transform grinderBeans;
        public Transform grinderStream;
        public Transform grinderCrank;
        public Transform drawerGrounds;
        public Transform dripperGrounds;
        public Transform dripperWater;     // Drain シェイプキー
        public Transform dripStream;
        public Transform serverCoffee;     // L0/L25/L50/L75 シェイプキー
        public Transform mugCoffee;

        [Header("注ぐ")]
        public ParticleSystem kettlePour;
        public ParticleSystem serverPour;
        public float pourAngle = 45f;

        [Header("音")]
        public AudioSource grindAudio;
        public AudioSource gulpAudio;

        [Header("グラインダーのボウル（Use 用の当たり判定）")]
        public Collider grindCollider;

        [Header("時間・量")]
        public float grindSeconds = 4f;
        public float brewSeconds = 10f;
        public int waterHitsToFill = 40;
        public int coffeeHitsToFill = 25;
        public float sipSeconds = 1.2f;     // 一口でコーヒーが減るのにかかる時間

        // ---- 同期する状態 ----
        [UdonSynced] bool scoopFull;
        [UdonSynced] bool bowlFull;
        [UdonSynced] bool drawerFull;
        [UdonSynced] bool filterGrounds;
        [UdonSynced] int grindStartMs;   // 0 = 挽いていない
        [UdonSynced] int filterWater;    // 当たった水の数
        [UdonSynced] int brewStartMs;    // 0 = 抽出していない
        [UdonSynced] bool serverFull;
        [UdonSynced] int mugLevel;       // 0〜3
        [UdonSynced] int mugHits;

        // 置いたときの「上」方向（各道具のローカル座標）。ビルダーが設定する
        [HideInInspector] public Vector3 kettleUpLocal;
        [HideInInspector] public Vector3 serverUpLocal;
        [HideInInspector] public Vector3 crankAxisLocal;
        Quaternion crankRestRotation;
        // 道具の初期位置（スプーン, ドロワー, ケトル, サーバー, マグ の順。ローカル座標）。ビルダーが設定する
        [HideInInspector] public Vector3[] restPos;
        [HideInInspector] public Quaternion[] restRot;
        SkinnedMeshRenderer waterSmr, serverSmr;
        float lastSyncedLocal;
        // マグの液面の高さ（local Z）。3→満杯 2 1 0→空。
        // 底のほうは厚みで見えないので、1/3 ではなく 0.5 などにしてある（3回目で初めて空に見える）
        float[] mugHeights = { 0f, 0.5f, 0.76f, 1f };
        float mugShown, mugFrom, mugTo, mugAnimStart = -100f;
        float lastDrinkTime = -100f;

        void Start()
        {
            waterSmr = dripperWater.GetComponent<SkinnedMeshRenderer>();
            serverSmr = serverCoffee.GetComponent<SkinnedMeshRenderer>();
            server.pickupable = false;
            crankRestRotation = grinderCrank.localRotation;
            ApplyVisuals();
        }

        // ================= 毎フレーム =================
        void Update()
        {
            CheckTouches();
            UpdateTimedAnimations();
            UpdateMug();
            UpdatePour(kettlePour, kettle.transform, kettleUpLocal, true);
            UpdatePour(serverPour, server.transform, serverUpLocal, serverFull);
        }

        bool HeldByMe(VRCPickup p)
        {
            return p.IsHeld && Networking.IsOwner(p.gameObject);
        }

        void CheckTouches()
        {
            // ① スプーンを持ったまま豆袋にタッチ → 豆が盛られる
            if (!scoopFull && HeldByMe(scoop) && Near(scoopBowl, beanBagTouch))
            {
                TakeOwnership(); scoopFull = true; Commit();
            }
            // ② 豆の乗ったスプーンをグラインダーのボウルへ
            if (scoopFull && !bowlFull && grindStartMs == 0 && !drawerFull && HeldByMe(scoop) && Near(scoopBowl, grinderBowlTouch))
            {
                TakeOwnership(); scoopFull = false; bowlFull = true; Commit();
            }
            // ④ 粉の入ったドロワーをドリッパーにタッチ → フィルターに粉
            if (drawerFull && !filterGrounds && HeldByMe(drawer) && Near(drawerCenter, dripperTouch))
            {
                TakeOwnership(); drawerFull = false; filterGrounds = true; filterWater = 0; Commit();
            }
        }

        bool Near(Transform a, Transform b)
        {
            return Vector3.Distance(a.position, b.position) < touchRadius;
        }

        // ================= ③ 豆を挽く =================
        public void TryGrind()
        {
            if (!bowlFull || grindStartMs != 0) return;
            TakeOwnership();
            grindStartMs = Networking.GetServerTimeInMilliseconds();
            if (grindStartMs == 0) grindStartMs = 1;
            Commit();
        }

        // ================= ⑥ 水がフィルターに当たった =================
        public void OnWaterHit()
        {
            if (!Networking.IsOwner(kettle.gameObject)) return; // 注いでいる人だけが数える
            if (!filterGrounds || brewStartMs != 0 || serverFull) return;
            TakeOwnership();
            filterWater++;
            if (filterWater >= waterHitsToFill)
            {
                // ⑦ 抽出開始
                brewStartMs = Networking.GetServerTimeInMilliseconds();
                if (brewStartMs == 0) brewStartMs = 1;
                Commit();
            }
            else if (Time.time - lastSyncedLocal > 0.25f) Commit();
            else ApplyVisuals();
        }

        // ================= ⑩ コーヒーがマグに当たった =================
        public void OnCoffeeHit()
        {
            if (!Networking.IsOwner(server.gameObject)) return;
            if (!serverFull || mugLevel > 0) return;
            TakeOwnership();
            mugHits++;
            if (mugHits >= coffeeHitsToFill)
            {
                mugLevel = 3; mugHits = 0;
                serverFull = false; // サーバーは空になる → もう一度最初から淹れられる
                filterGrounds = false; filterWater = 0;
                Commit();
            }
        }

        // ================= ⑪ 飲む =================
        public void Drink()
        {
            if (mugLevel <= 0) return;
            if (Time.time - lastDrinkTime < 0.5f) return; // 1回の Use で2回減らない
            lastDrinkTime = Time.time;
            TakeOwnership();
            mugLevel--;
            Commit();
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(PlayGulp));
        }

        public void PlayGulp()
        {
            if (gulpAudio != null) gulpAudio.Play();
        }

        // ================= 時間で進むアニメ =================
        void UpdateTimedAnimations()
        {
            int now = Networking.GetServerTimeInMilliseconds();

            // ③ 挽く
            if (grindStartMs != 0)
            {
                float t = (now - grindStartMs) / 1000f / grindSeconds;
                if (t >= 1f)
                {
                    if (Networking.IsOwner(gameObject))
                    {
                        grindStartMs = 0; bowlFull = false; drawerFull = true; Commit();
                    }
                    t = 1f;
                }
                t = Mathf.Clamp01(t);
                grinderCrank.Rotate(crankAxisLocal, 540f * Time.deltaTime, Space.Self);
                SetScale(grinderBeans, 1f - t);
                SetScale(drawerGrounds, t);
                grinderStream.localScale = Vector3.one;
                if (grindAudio != null && !grindAudio.isPlaying) grindAudio.Play();
            }
            else
            {
                if (grindAudio != null && grindAudio.isPlaying) grindAudio.Stop();
            }

            // ⑦ 抽出：フィルターの水が減り、サーバーにコーヒーがたまる
            if (brewStartMs != 0)
            {
                float t = (now - brewStartMs) / 1000f / brewSeconds;
                if (t >= 1f)
                {
                    if (Networking.IsOwner(gameObject))
                    {
                        brewStartMs = 0; serverFull = true; filterWater = 0; Commit();
                    }
                    t = 1f;
                }
                t = Mathf.Clamp01(t);
                dripperWater.localScale = Vector3.one;
                waterSmr.SetBlendShapeWeight(0, t * 100f);
                SetServerLevel(t);
                dripStream.localScale = t < 0.98f ? Vector3.one : Vector3.zero;
            }
        }

        // ================= ⑤⑨ 傾けると注ぐ =================
        void UpdatePour(ParticleSystem ps, Transform body, Vector3 upLocal, bool hasLiquid)
        {
            if (ps == null) return;
            float angle = Vector3.Angle(body.TransformDirection(upLocal), transform.up);
            var em = ps.emission;
            em.enabled = hasLiquid && angle > pourAngle;
        }

        // ================= 同期 =================
        void TakeOwnership()
        {
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        }

        void Commit()
        {
            lastSyncedLocal = Time.time;
            RequestSerialization();
            ApplyVisuals();
        }

        public override void OnDeserialization()
        {
            ApplyVisuals();
        }

        /// <summary>同期した状態を見た目に反映（時間で進むものは Update 側）</summary>
        void ApplyVisuals()
        {
            SetScale(scoopBeans, scoopFull ? 1f : 0f);

            if (grindStartMs == 0)
            {
                SetScale(grinderBeans, bowlFull ? 1f : 0f);
                SetScale(drawerGrounds, drawerFull ? 1f : 0f);
                grinderStream.localScale = Vector3.zero;
            }

            SetScale(dripperGrounds, filterGrounds ? 1f : 0f);

            if (brewStartMs == 0)
            {
                dripStream.localScale = Vector3.zero;
                if (filterWater > 0)
                {
                    dripperWater.localScale = Vector3.one;
                    float f = Mathf.Clamp01((float)filterWater / waterHitsToFill);
                    waterSmr.SetBlendShapeWeight(0, (1f - f) * 100f);
                }
                else dripperWater.localScale = Vector3.zero;
                SetServerLevel(serverFull ? 1f : 0f);
            }

            // ⑧ たまり切ったサーバーだけ持てる（持っている最中は外さない）
            server.pickupable = serverFull || server.IsHeld;

            // ④の前：粉がたまるまでドロワーは持てない（持っている最中は外さない）
            drawer.pickupable = drawerFull || drawer.IsHeld;

            // ③の前：豆が入って、まだ挽いていないときだけボウルを Use できる
            if (grindCollider != null) grindCollider.enabled = bowlFull && grindStartMs == 0;
        }

        /// <summary>⑪ マグの量を、1回の流れでなめらかに目標の高さまで動かす（local Z が高さ）</summary>
        void UpdateMug()
        {
            float target = mugHeights[Mathf.Clamp(mugLevel, 0, 3)];
            if (target != mugTo)
            {
                mugFrom = mugShown; mugTo = target; mugAnimStart = Time.time;
            }
            float dur = target > mugFrom ? sipSeconds * 0.6f : sipSeconds;
            float k = Mathf.Clamp01((Time.time - mugAnimStart) / Mathf.Max(0.05f, dur));
            k = k * k * (3f - 2f * k); // ゆっくり始まってゆっくり止まる
            mugShown = Mathf.Lerp(mugFrom, mugTo, k);
            if (mugShown > 0.001f) mugCoffee.localScale = new Vector3(1f, 1f, mugShown);
            else mugCoffee.localScale = Vector3.zero;
        }

        void SetScale(Transform t, float s)
        {
            t.localScale = Vector3.one * s;
        }

        /// <summary>f=0 空 ～ 1 満杯。L0=100 で0%、全部0で100%</summary>
        void SetServerLevel(float f)
        {
            if (f <= 0.001f) { serverCoffee.localScale = Vector3.zero; return; }
            serverCoffee.localScale = Vector3.one;
            float w0 = 0, w25 = 0, w50 = 0, w75 = 0;
            if (f < 0.25f) { float k = f / 0.25f; w0 = 1 - k; w25 = k; }
            else if (f < 0.5f) { float k = (f - 0.25f) / 0.25f; w25 = 1 - k; w50 = k; }
            else if (f < 0.75f) { float k = (f - 0.5f) / 0.25f; w50 = 1 - k; w75 = k; }
            else { float k = (f - 0.75f) / 0.25f; w75 = 1 - k; }
            serverSmr.SetBlendShapeWeight(0, w0 * 100f);
            serverSmr.SetBlendShapeWeight(1, w25 * 100f);
            serverSmr.SetBlendShapeWeight(2, w50 * 100f);
            serverSmr.SetBlendShapeWeight(3, w75 * 100f);
        }

        /// <summary>
        /// リセットボタン：全部を手順①の前（スプーンに豆を入れる前）に戻し、道具を初期位置に戻す。
        /// 道具は持っている人がいても手から離れる（オーナーを取って Respawn するため）。
        /// </summary>
        public void ResetAll()
        {
            TakeOwnership();
            scoopFull = bowlFull = drawerFull = filterGrounds = serverFull = false;
            grindStartMs = brewStartMs = 0;
            filterWater = mugLevel = mugHits = 0;
            Commit();

            RespawnPickup(scoop, 0);
            RespawnPickup(drawer, 1);
            RespawnPickup(kettle, 2);
            RespawnPickup(server, 3);
            RespawnPickup(mug, 4);
            SendCustomNetworkEvent(VRC.Udon.Common.Interfaces.NetworkEventTarget.All, nameof(ResetLocalVisuals));
        }

        void RespawnPickup(VRCPickup p, int i)
        {
            Networking.SetOwner(Networking.LocalPlayer, p.gameObject);
            if (p.IsHeld) p.Drop();
            var t = p.transform;
            t.localPosition = restPos[i];
            t.localRotation = restRot[i];
        }

        /// <summary>各自の画面で、アニメ途中のもの（液面・ハンドル）もすぐ初期状態にする</summary>
        public void ResetLocalVisuals()
        {
            mugShown = mugFrom = mugTo = 0f;
            mugCoffee.localScale = Vector3.zero;
            grinderCrank.localRotation = crankRestRotation;
            if (grindAudio != null) grindAudio.Stop();
            ApplyVisuals();
        }
    }
}
