using UdonSharp;
using UnityEngine;

namespace VRChatCoffee
{
    /// <summary>③ 豆の入ったグラインダーのボウルを Use（Interact）すると挽く</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class CoffeeGrindButton : UdonSharpBehaviour
    {
        public CoffeeStation station;
        public override void Interact() { station.TryGrind(); }
    }
}
