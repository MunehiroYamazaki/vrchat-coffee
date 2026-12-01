using UdonSharp;
using UnityEngine;

namespace VRChatCoffee
{
    /// <summary>押すと全部を最初（手順①の前）に戻すボタン</summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class CoffeeResetButton : UdonSharpBehaviour
    {
        public CoffeeStation station;
        public override void Interact() { station.ResetAll(); }
    }
}
