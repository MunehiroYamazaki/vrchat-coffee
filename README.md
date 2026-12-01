# VRChat Coffee ☕

ハンドドリップコーヒー(豆挽き → ドリップ → 注ぐ)のアニメーション付き3Dモデル。

## 構成
- `coffee.blend` … Blender 5.1 元データ
- `textures/` … 元テクスチャ
- `Unity/Assets/VRChatCoffee/` … Unityにそのままコピーできるフォルダ
  - `Models/Coffee.fbx` … アニメーション(0–460f, 24fps)・シェイプキー込み
  - `Textures/` … テクスチャ
  - `Editor/CoffeeSetup.cs` … 自動セットアップスクリプト

## Unityでの使い方
1. `Unity/Assets/VRChatCoffee` フォルダを Unityプロジェクトの `Assets/` 直下にコピー
   (FBXのインポート設定: 軸変換・BlendShape・Generic・クリップ名 `CoffeeBrew` は自動適用)
2. メニュー **Tools > VRChat Coffee > Setup (Materials + Animator + Prefab)** を実行
3. `Assets/VRChatCoffee/Prefabs/Coffee.prefab` をシーンに配置

### 生成されるもの
- `Materials/` … Standardシェーダーのマテリアル14種(ガラス・コーヒー液は透過)
- `Animations/Coffee.controller` … `Idle` → (Trigger `Brew`) → `CoffeeBrew` → `Idle`
- `Prefabs/Coffee.prefab` … Animator設定済み

### アニメーションの再生
- Udonから: `animator.SetTrigger("Brew");`
- 常に自動再生したい場合: Controllerの Default State を `CoffeeBrew` にする
