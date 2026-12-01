using UdonSharp;
using UnityEngine;

namespace VRChatCoffee
{
    /// <summary>
    /// ⑩ サーバーのコーヒーが当たると満タン（Rigidbody付きなので当たりの通知はこちらに来る）
    /// ⑪ 持って Use すると飲む
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class CoffeeMug : UdonSharpBehaviour
    {
        public CoffeeStation station;
        public ParticleSystem coffeeParticles;
        public override void OnPickupUseDown() { station.Drink(); }
        void OnParticleCollision(GameObject other)
        {
            if (other == coffeeParticles.gameObject) station.OnCoffeeHit();
        }
    }
}
