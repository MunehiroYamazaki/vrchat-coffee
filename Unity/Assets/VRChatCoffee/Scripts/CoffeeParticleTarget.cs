using UdonSharp;
using UnityEngine;

namespace VRChatCoffee
{
    /// <summary>
    /// パーティクルの当たり判定。
    /// ⑥ フィルター：ケトルの水が当たる → station.OnWaterHit
    /// ⑩ マグ：サーバーのコーヒーが当たる → station.OnCoffeeHit
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class CoffeeParticleTarget : UdonSharpBehaviour
    {
        public CoffeeStation station;
        public ParticleSystem source;
        public bool isMug;

        void OnParticleCollision(GameObject other)
        {
            if (other != source.gameObject) return;
            if (isMug) station.OnCoffeeHit();
            else station.OnWaterHit();
        }
    }
}
