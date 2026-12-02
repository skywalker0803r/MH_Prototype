# Mixamo 角色動畫接入指南

> 程式端已完成：匯入設定、槽位自動對應、Animator 自動產生、武器掛手骨、蓄力停格、判定時間軸預覽。
> 你只需要：**下載 FBX → 放進資料夾 → 按一個選單**。

---

## 1. 下載角色（1 個）

到 <https://www.mixamo.com> 登入（Adobe 帳號，免費）→ 上方 **Characters** → 選一個人形角色（例如 Y Bot，或搜尋 knight / paladin）。

| 下載選項 | 設定 |
|---|---|
| Format | **FBX for Unity (.fbx)** |
| Pose | **T-pose** |

下載後把檔名改成 **`Hunter.fbx`**。

> 選**不含武器道具**的版本（名稱沒有「W/Prop」的角色，例如選 Maria J J Ong 而不是 Maria W/Prop J J Ong），否則角色手上會多一把自帶的劍。

---

## 2. 下載動畫

上方 **Animations** → 搜尋關鍵字 → 選一支 → 右側勾 **In Place**（有這個選項的話）→ Download：

| 下載選項 | 設定 |
|---|---|
| Format | **FBX for Unity (.fbx)** |
| Skin | **Without Skin** |
| Frames per Second | 30 |
| Keyframe Reduction | none |

**檔名保留 Mixamo 預設**即可（例如 `Great Sword Slash.fbx`），自動對應是看檔名裡的關鍵字。

| 槽位 | Mixamo 搜尋 | 對應關鍵字（檔名需包含） | 必要 |
|---|---|---|---|
| 納刀 Idle | `idle`（例：Breathing Idle） | idle | ★ |
| 納刀 走 | `walking` | walk | |
| 納刀 跑 | `running` / `standard run` | run / jog | ★ |
| 納刀 衝刺 | `fast run` / `sprint` | sprint / fast run | |
| 拔刀 Idle | `great sword idle` | sword + idle | ★ |
| 拔刀 走 | `great sword walk` | sword + walk | |
| 拔刀 | `draw sword` / `great sword draw` | draw / unsheath / withdraw | |
| 收刀 | `sheath` | sheath | |
| 翻滾 | `roll`（例：Sprinting Forward Roll） | roll / dodg / dive | ★ |
| 喘氣 | `tired` / `out of breath` | tired / out of breath | |
| 小硬直 | `great sword impact` / `hit reaction` | impact / hit | ★ |
| 擊退 | `big hit` / `stumble` | big hit / stumble / knockback | |
| 倒地 | `knocked down` / `falling back` | knocked down / falling back | |
| 起身 | `getting up` / `stand up` | getting up / stand up | |
| 蓄力斬 | `great sword slash` / `great sword downward slash` | downward slash / sword + slash | ★ |
| 強蓄力斬 | `great sword power slash` | power slash | |
| 真蓄力斬 | `great sword jump attack` 或任一重劈 | jump attack / power slash | |
| 橫掃 | `great sword` 系列中的橫向揮砍 / `spin` | horizontal / spin / slash | |
| 鐵山靠 | `great sword kick` / 任一衝撞 | kick / shoulder / impact | |

- Mixamo 的動畫名稱偶爾會調整，**搜不到就找最接近的**；檔名對不上也沒關係，之後在 Inspector 手動拖就好。
- 標 ★ 的建議先下載；缺少的槽位會自動略過（例如沒有收刀動畫，收刀時就維持前一個姿勢）。
- 三種蓄力斬可以共用同一支 Slash 動畫。

---

## 3. 放進專案並一鍵設定

1. 在 Unity 建立資料夾 **`Assets/Art/Hunter/`**，把 `Hunter.fbx` 與所有動畫 FBX 拖進去（可以放子資料夾）。
2. 選單 **MH ▸ Animation ▸ Run All (1 → 4)**。
3. 看 Console 的對應結果（紅字 = 沒找到），需要的話到 `Assets/Data/Player/PlayerAnimationSet` 手動拖曳修正，再執行 **3. Build Animator Controller** 與 **4. Setup Character Model**。
4. 按 Play。HUD 上方 Console 會顯示「角色動畫模式（Animator）」。

各步驟也可以單獨執行：

| 選單 | 做什麼 |
|---|---|
| 1. Fix Mixamo Imports | Humanoid、共用 Avatar、Loop、Root Motion 全部 Bake Into Pose（原地播放）、clip 改名 |
| 2. Auto-Fill Animation Set | 依檔名填入槽位（只填空的，不會覆蓋你手動改過的） |
| 3. Build Animator Controller | 產生 `Assets/Animations/Player/MH_Player.controller`（無轉換線，程式 CrossFade） |
| 4. Setup Character Model | 角色放進 Hunter、建立手 / 背插槽、隱藏膠囊、隱藏角色自帶的武器道具 |
| 5. Auto-Detect Attack Timing | 依動作量自動截取攻擊動畫（去掉前後待機）、找蓄力停格與判定窗口 |
| Attack Timeline | 對照動畫調整判定 / 蓄力停格 |
| Revert To Capsule | 回到膠囊替身 |

> 之後執行 **MH ▸ Rebuild Full Test Scene** 時，若動畫資產已就緒會自動套上角色模型。

---

## 4. 調整握劍位置（第一次一定要做）

不同角色的手骨方向不同，大劍的預設位置只是猜測：

1. Play → 按 **E / X** 拔刀。
2. Hierarchy 展開 `Hunter/Model/…/RightHand/Socket_Hand/WeaponPivot`，用旋轉 / 移動工具調到「握住劍柄、劍尖朝前上」。
3. 選 `Hunter`，在 **WeaponSocketSwitcher** 元件右上角 ⋮ → **Capture Current Offset**（數值存進 `GS_Weapon` 資產，離開 Play 不會遺失）。
4. 再按 **E / X** 收刀，同樣調整背上的位置並 Capture。

---

## 5. 對齊判定與動畫

膠囊時代的判定時間是估的，換上真實動畫後要對齊：

1. 離開 Play，選單 **MH ▸ Animation ▸ Attack Timeline**，在 Project 點選招式（例如 `GS_ChargeSlash`）。
2. 勾 **Preview**，拖動時間軸，Scene 裡角色會擺出該時間點的姿勢（劍會暫時放到手上）。
3. 劍剛要砍到目標時按 **Hit 開始 = 這裡**，揮過去後按 **Hit 結束 = 這裡**。
4. 蓄力招式：找到「劍舉到最高」那一格，按 **把目前預覽位置設為蓄力停格**。
5. 想讓動畫以原速播放：按 **Sync Duration To Clip**（會改招式的 duration / windupDuration）。

---

## 6. 設計說明

- **遊戲時間為主、動畫配合**：狀態的時間軸（AttackActionSO.duration、翻滾 duration…）決定一切，動畫以 `ActionSpeed` 參數拉伸播放。判定、取消窗口、頓幀、霸體完全不需要改。
- **單支動畫做蓄力**：蓄力招式播 `clipStart → chargeHold` 當舉劍，蓄力中 `ActionSpeed = 0` 停格，放開後從同一格播到 `clipEnd`。
- **原地播放**：所有 clip 的 Root Motion 都烘進姿勢，位移一律由 PlayerMotor（翻滾曲線、出招踏步）控制。
- **頓幀**：角色 LocalClock 凍結時 `animator.speed = 0`。
- **Animation Event**：一般不需要。若想改用動畫事件觸發判定，在 PlayerController 勾 `useAnimationEvents`，於 clip 加事件（函式名 `Fire`，Int 參數 1 = HitboxOn、2 = HitboxOff）。
