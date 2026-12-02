# MH_Prototype — 架構設計文件（大劍 Greatsword）

> 引擎：Unity 6.6 ／ URP 17.6 ／ Input System 1.20.1
> 版本：v0.1（架構審閱用，尚未實作）
> 範圍：輸入緩衝、玩家狀態機、耐力、數據驅動招式、武器軌跡碰撞判定

---

## 0. 設計原則

| 原則 | 說明 |
|---|---|
| **狀態機是唯一的「決策者」** | 輸入、耐力、受擊都只「提供事實」（有指令、耐力歸零、被打了），由當前 `PlayerState` 決定是否轉換。避免多個系統各自改動畫或位置。 |
| **數據驅動** | 所有數值（動作值、蓄力門檻、取消窗口、頓幀、耐力消耗）放在 ScriptableObject，程式內不寫魔術數字。 |
| **程式驅動 Animator** | 狀態切換時以 `Animator.CrossFadeInFixedTime(hash)` 直接播放，Animator Controller 只放狀態與 BlendTree、**不畫轉換線**。動畫是「表現」，邏輯時間軸由狀態與 SO 掌握。 |
| **本地時間（Local Time）** | 頓幀不改 `Time.timeScale`，而是讓角色自己的時鐘暫停（`animator.speed = 0` + 狀態使用 `ctx.LocalDeltaTime`）。鏡頭、UI、其他角色不受影響。 |
| **組合優於繼承** | `PlayerController` 只是組裝根（Composition Root），把 Motor、Stamina、InputBuffer、WeaponTracer 等元件組成 `PlayerContext` 交給狀態使用。 |
| **可除錯** | 每個系統都提供 Gizmos 或 Debug HUD（目前狀態、緩衝內容、耐力、Hitbox 掃描框）。 |

---

## 1. 資料夾結構（`Assets/Scripts/`）

專案中已存在 `Combat / Core / Data / Player` 四個資料夾，沿用並新增 `Input`、`Camera`。

```
Assets/
├─ Input/
│  └─ MH_Controls.inputactions        # 新建（保留預設的 InputSystem_Actions 不動）
├─ Data/                              # SO 資產實例（非程式碼）
│  ├─ Weapons/Greatsword/
│  │  ├─ GS_Weapon.asset              (WeaponDataSO)
│  │  ├─ GS_DrawSlash.asset           (AttackActionSO)
│  │  ├─ GS_ChargeSlash.asset
│  │  └─ GS_WideSlash.asset
│  └─ Player/
│     ├─ PlayerLocomotionConfig.asset
│     ├─ DodgeConfig.asset
│     ├─ StaminaConfig.asset
│     └─ InputBufferConfig.asset
└─ Scripts/
   ├─ MH.Runtime.asmdef               # 單一 Runtime 組件；Editor 工具另開 MH.Editor.asmdef
   ├─ Core/                           # namespace MH.Core     — 與玩法無關的基礎設施
   │  ├─ StateMachine/
   │  │  ├─ IState.cs
   │  │  └─ StateMachine.cs           # 泛型 StateMachine<TId, TState>
   │  ├─ Time/
   │  │  ├─ LocalClock.cs             # 角色本地時鐘（頓幀暫停）
   │  │  └─ HitstopService.cs
   │  └─ Utils/
   │     ├─ CooldownTimer.cs
   │     └─ DebugDraw.cs              # 延遲消失的 Gizmo 繪製
   ├─ Input/                          # namespace MH.Input
   │  ├─ CommandType.cs               # enum + [Flags] CommandMask
   │  ├─ BufferedCommand.cs
   │  ├─ InputBuffer.cs
   │  └─ PlayerInputReader.cs         # 包裝 Input System → 連續值 + 指令推入緩衝
   ├─ Player/                         # namespace MH.Player
   │  ├─ PlayerController.cs          # 組裝根 / MonoBehaviour 進入點
   │  ├─ PlayerContext.cs             # 狀態共用的依賴容器
   │  ├─ PlayerMotor.cs               # CharacterController 移動、轉向、重力、Root Motion 接收
   │  ├─ PlayerAnimator.cs            # Animator 包裝（hash 快取、CrossFade、參數）
   │  ├─ AnimationEventRelay.cs       # 掛在 Animator 物件上，轉送 Animation Event
   │  ├─ Stamina/
   │  │  └─ StaminaSystem.cs
   │  └─ States/
   │     ├─ PlayerStateId.cs
   │     ├─ PlayerState.cs            # 抽象基底
   │     ├─ PlayerStateMachine.cs
   │     ├─ SheathedLocomotionState.cs   # 納刀 Idle / Walk / Sprint
   │     ├─ DrawnLocomotionState.cs      # 拔刀 Idle / 慢走
   │     ├─ UnsheatheState.cs
   │     ├─ SheatheState.cs
   │     ├─ DodgeRollState.cs
   │     ├─ AttackStateBase.cs           # 攻擊共通：播 SO、取消窗口、Hitbox 開關
   │     ├─ ChargeSlashState.cs
   │     ├─ WideSlashState.cs
   │     ├─ HitStaggerState.cs
   │     └─ ExhaustedState.cs            # 耐力歸零喘氣
   ├─ Combat/                         # namespace MH.Combat
   │  ├─ IDamageable.cs
   │  ├─ HitInfo.cs                   # struct：攻擊結果（傷害、部位、反應、命中點）
   │  ├─ AttackContext.cs             # struct：本次揮擊參數（來源、SO、蓄力等級）
   │  ├─ Hurtbox.cs
   │  ├─ DamageReceiver.cs            # IDamageable 實作，掛角色根
   │  ├─ WeaponTracer.cs              # 武器軌跡採樣 + OverlapBox
   │  ├─ HitList.cs                   # 單次揮擊重複命中過濾
   │  ├─ DamageCalculator.cs          # 純函式
   │  └─ HitReactionType.cs
   ├─ Data/                           # namespace MH.Data — SO 類別定義
   │  ├─ AttackActionSO.cs
   │  ├─ WeaponDataSO.cs
   │  ├─ PlayerLocomotionConfigSO.cs
   │  ├─ DodgeConfigSO.cs
   │  ├─ StaminaConfigSO.cs
   │  └─ InputBufferConfigSO.cs
   └─ Camera/                         # namespace MH.CameraSystem（Day 1-2）
      └─ ThirdPersonCameraRig.cs
```

**實體層級（Player Prefab）**

```
Player (PlayerController, PlayerMotor, CharacterController, DamageReceiver, PlayerInputReader)
├─ Model (Animator, AnimationEventRelay, PlayerAnimator)
│  └─ ...骨架
│     └─ hand_R
│        └─ Greatsword (WeaponTracer)
│           ├─ TracePoint_0 (劍根)
│           ├─ TracePoint_1 … TracePoint_4 (劍尖)
├─ Hurtbox_Body (CapsuleCollider isTrigger, Hurtbox)  [Layer: PlayerHurtbox]
└─ CameraTarget (鏡頭跟隨點)
```

**Physics Layers**：`Player`、`Enemy`、`PlayerHurtbox`、`EnemyHurtbox`、`Environment`。武器查詢只對 `EnemyHurtbox` 做 Overlap；Layer Collision Matrix 中 Hurtbox 層之間全部關閉（它們只被查詢，不參與物理接觸）。

---

## 2. 依賴關係

```
          ┌──────────────────┐
          │ PlayerInputReader│──推入──▶ InputBuffer
          └──────────────────┘              ▲ TryConsume
                                            │
 Hurtbox ─▶ DamageReceiver ─OnHit─▶ PlayerController ──Tick──▶ PlayerStateMachine ──▶ 當前 PlayerState
                                         │                                          │ 使用
 AnimationEventRelay ─事件─▶────────────┘                                          ▼
                                                         PlayerContext { Motor, Animator, Stamina,
                                                                         InputBuffer, Input, Tracer,
                                                                         Weapon(SO), Configs, Clock }
 WeaponTracer ─命中─▶ IDamageable(敵人) ； ─命中事件─▶ HitstopService ─▶ 雙方 LocalClock
```

規則：`Core` 不依賴任何其他模組；`Data` 只依賴 `Core`；`Combat` 依賴 `Core/Data`；`Player` 依賴全部；`Input` 只依賴 `Core` 與 Input System。

---

## 3. 模組一：輸入緩衝與指令系統（`MH.Input`）

### 3.1 Input Actions 設計（新建 `MH_Controls.inputactions`）

現有的 `InputSystem_Actions` 是 Unity 範本（Move/Look/Attack/Jump/Crouch…），不符合魔物獵人的配置，建議新建一份並勾選 **Generate C# Class**（產生 `MHControls` 類別，型別安全、不靠字串）。

| Action | 型別 | 鍵鼠 | 手把 (Xbox / PS) | 用途 |
|---|---|---|---|---|
| `Move` | Value Vector2 | WASD | 左搖桿 | 移動 |
| `Look` | Value Vector2 | 滑鼠 Delta | 右搖桿 | 鏡頭 |
| `Sprint` | Button | Left Shift | RT / R2 | 納刀衝刺（Hold） |
| `Attack` | Button | 滑鼠左鍵 | Y / △ | 拔刀斬、蓄力斬（Hold 蓄力） |
| `Special` | Button | 滑鼠右鍵 | B / ○ | 橫掃 |
| `Dodge` | Button | Space | A / × | 翻滾 |
| `Sheathe` | Button | E | X / □ | 收刀 / 拔刀（納刀時亦可作互動） |
| `CameraReset` | Button | Q | LB / L1 | 鏡頭回正（Day 1-2） |

### 3.2 `CommandType.cs`

```csharp
public enum CommandType : byte { None, Attack, Special, Dodge, Sheathe }

[Flags]
public enum CommandMask { None = 0, Attack = 1 << 1, Special = 1 << 2, Dodge = 1 << 3, Sheathe = 1 << 4, All = ~0 }
```

只有「離散指令（按下的瞬間）」進入緩衝。**連續狀態**（移動向量、Sprint 是否按住、Attack 是否按住）由 `PlayerInputReader` 直接以屬性提供，不進緩衝。

### 3.3 `BufferedCommand.cs`（struct）

| 欄位 | 型別 | 說明 |
|---|---|---|
| `Type` | `CommandType` | 指令 |
| `Timestamp` | `float` | 按下時的 `Time.unscaledTime` |
| `MoveInput` | `Vector2` | 按下當下的搖桿方向（翻滾方向要用「按的那一刻」，不是執行那一刻） |
| `Consumed` | `bool` | 已被消費 |

### 3.4 `InputBuffer.cs`（純 C# 類別，非 MonoBehaviour）

**職責**：保存最近的指令，在有效期內等待狀態來「消費」。

| 成員 | 說明 |
|---|---|
| `InputBufferConfigSO config` | `defaultWindow = 0.2f`，以及可依指令覆寫的 `perCommandWindow`（例如 Dodge 0.25s） |
| `BufferedCommand[] _ring`（容量 8） | 環狀緩衝，零 GC |
| `void Push(CommandType, Vector2 move)` | 由 InputReader 呼叫 |
| `bool TryConsume(CommandMask allowed, out BufferedCommand cmd)` | 從**最新**往舊找第一個「未過期、未消費、在 allowed 內」的指令，標記已消費並回傳 |
| `bool TryConsume(CommandMask allowed, CommandType[] priority, out cmd)` | 同一時間有多個指令時依優先序（預設 `Dodge > Special > Attack > Sheathe`） |
| `bool Peek(CommandType)` | 只看不吃（例如 UI 提示） |
| `void Clear()` | 受擊、暫停、過場時清空 |
| `void Prune(float now)` | 每幀清掉過期指令 |

**時間基準**：使用 `Time.unscaledTime`。因為頓幀用本地時鐘實作，在頓幀期間按下的指令仍能正常緩衝、不會因角色被凍結而延長或縮短有效期。

**你的範例如何運作**（攻擊後搖結束前 0.2 秒按下翻滾）：

```
時間 ──────────────────────────────────────────────▶
攻擊動畫     [ 前搖 | 判定 |      後搖                ]
取消窗口                       [ Dodge/Attack 可取消 ──▶ 動畫結束
按下 Dodge              ▲ t=0.55s (Push 進緩衝, 有效到 0.75s)
窗口開啟                       ▲ t=0.70s → 狀態呼叫 TryConsume(Dodge) 成功 → 立刻進入 DodgeRoll
```

關鍵：**緩衝只負責記住，不負責執行**。狀態只在自己「可取消窗口」開啟的每一幀呼叫 `TryConsume(allowedMask)`，所以窗口一開就會在同一幀轉換，不會晚一幀。

### 3.5 `PlayerInputReader.cs`（MonoBehaviour）

| 成員 | 說明 |
|---|---|
| `MHControls _controls` | 產生的 C# 類別 |
| `Vector2 Move { get; }`、`Vector2 Look { get; }` | 每幀讀值 |
| `bool SprintHeld`、`bool AttackHeld` | `IsPressed()`；蓄力用 `AttackHeld` 判斷放開 |
| `InputBuffer Buffer` | 由 PlayerController 注入 |
| `OnEnable/OnDisable` | 啟用/停用 Action Map，訂閱 `performed` 事件 → `Buffer.Push(...)` |
| `bool InputLocked` | 過場、選單時不推指令 |

> 為什麼 `AttackHeld` 不進緩衝？蓄力斬需要知道「進入狀態時是否**仍按著**」。若玩家在前一招後搖輕點 Attack 就放開，緩衝的 Attack 會觸發 ChargeSlash，但進入時 `AttackHeld == false` → 直接以 Lv0 出招，行為符合原作。

---

## 4. 模組二：玩家狀態機（`MH.Player.States`）

### 4.1 核心類別

**`IState`**（Core）：`Enter()`、`Exit()`、`Tick(float dt)`、`FixedTick(float dt)`。

**`StateMachine<TId, TState>`**（Core，泛型，敵人 AI 也能重用）

| 成員 | 說明 |
|---|---|
| `Dictionary<TId, TState> _states` | 註冊表 |
| `TState Current`、`TId CurrentId`、`TId PreviousId` | |
| `void ChangeState(TId id)` | 若在 `Tick` 中呼叫則**延遲到本幀 Tick 結束才切換**（避免 Exit/Enter 重入） |
| `event Action<TId, TId> OnStateChanged` | Debug HUD、音效用 |
| `RingBuffer<TId> History`（容量 16） | 除錯：最近轉換紀錄 |

**`PlayerStateId`**：`SheathedLocomotion, DrawnLocomotion, Unsheathe, Sheathe, DodgeRoll, ChargeSlash, WideSlash, HitStagger, Exhausted`

**`PlayerStateMachine`** 繼承 `StateMachine<PlayerStateId, PlayerState>`，額外提供：
- `void ForceHit(HitInfo hit)`：受擊專用入口，略過一般轉換流程但會詢問當前狀態的 `CanBeInterrupted(hit)`（為未來的霸體 / 鐵壁留口）。
- `void SetPendingArgs<T>(T args)`：轉換時帶參數（例如翻滾方向、要播的 AttackActionSO）。

**`PlayerContext`**（純 C#，所有狀態共用）

| 欄位 | 說明 |
|---|---|
| `PlayerController Controller`、`Transform Root` | |
| `PlayerMotor Motor`、`PlayerAnimator Anim` | |
| `PlayerInputReader Input`、`InputBuffer Buffer` | |
| `StaminaSystem Stamina` | |
| `WeaponTracer Tracer`、`WeaponDataSO Weapon` | |
| `PlayerLocomotionConfigSO Locomotion`、`DodgeConfigSO Dodge` | |
| `LocalClock Clock` | `Clock.DeltaTime` 在頓幀時為 0 |
| `bool IsWeaponDrawn` | 拔刀/納刀狀態 |
| `bool IsInvulnerable` | 無敵幀旗標，由 DodgeRoll 設定，DamageReceiver 讀取 |
| `Transform CameraTransform` | 把輸入轉成相對鏡頭方向 |

**`PlayerState`（抽象基底）**

| 成員 | 說明 |
|---|---|
| `protected PlayerContext Ctx`、`protected PlayerStateMachine Machine` | |
| `protected float StateTime` | 以 `Ctx.Clock.DeltaTime` 累加（頓幀時不前進） |
| `virtual bool BlocksStaminaRegen => false` | 衝刺、翻滾中為 true |
| `virtual bool CanBeInterrupted(in HitInfo hit) => true` | 預留霸體 |
| `virtual void OnAnimEvent(AnimEventType e)` | 接收 AnimationEventRelay 轉送 |
| `protected bool TryBufferedTransition(CommandMask mask)` | 共用：吃緩衝 → 依指令對應到下一個狀態 |
| `protected Vector3 CameraRelative(Vector2 input)` | 共用 |

### 4.2 各狀態職責與轉換條件

#### `SheathedLocomotionState`（納刀 Idle / 走 / 衝刺）
- **Enter**：CrossFade 到納刀移動 BlendTree。
- **Tick**：依 `Input.Move` 相對鏡頭方向移動、轉向；`SprintHeld && Move > 死區 && Stamina > 0` → 衝刺速度並 `Stamina.Drain(sprintCostPerSec)`。BlendTree 參數 `Speed`。
- `BlocksStaminaRegen`：衝刺時 true。
- 每幀以 `CommandMask.All` 檢查緩衝（納刀狀態永遠可被指令中斷）。

| 條件 | → 目標 |
|---|---|
| Buffer: `Dodge` 且 `Stamina.CanAfford(dodgeCost)` | `DodgeRoll`（保持納刀） |
| Buffer: `Attack` | `ChargeSlash`（以 `Weapon.drawAttack` 拔刀斬，同時 `IsWeaponDrawn = true`） |
| Buffer: `Sheathe` | `Unsheathe` |
| 衝刺中 `Stamina.OnDepleted` | `Exhausted` |
| 受擊 | `HitStagger` |

#### `DrawnLocomotionState`（拔刀 Idle / 慢走）
大劍拔刀時只能慢走、不能衝刺（按 Sprint 會先自動收刀 → `Sheathe`，原作行為）。

| 條件 | → 目標 |
|---|---|
| Buffer: `Attack` | `ChargeSlash` |
| Buffer: `Special` | `WideSlash` |
| Buffer: `Dodge`（耐力足夠） | `DodgeRoll`（保持拔刀） |
| Buffer: `Sheathe` 或 `SprintHeld && Move > 死區` | `Sheathe` |
| 受擊 | `HitStagger` |

#### `UnsheatheState` / `SheatheState`
- 播放拔刀/收刀動畫；收刀期間可慢速移動（大劍收刀慢，是承擔風險的設計點）。
- 武器模型的「背上 ↔ 手上」切換由 Animation Event `WeaponToHand` / `WeaponToBack` 觸發，時機與動畫一致。
- `IsWeaponDrawn` 在事件觸發時才翻轉（不是 Enter 時），被打斷時也能保持一致。
- **取消窗口**：動畫正規化時間 ≥ `config.sheatheCancelStart` 後可吃 `Dodge`。
- 結束 → `DrawnLocomotion` / `SheathedLocomotion`；受擊 → `HitStagger`（若尚未觸發 `WeaponToBack`，仍維持拔刀）。

#### `DodgeRollState`（翻滾 + 無敵幀）
- **Enter**：`Stamina.TrySpend(Dodge.staminaCost)`；方向取 `BufferedCommand.MoveInput`（無輸入則角色正前方）並**瞬間轉向**；CrossFade 翻滾動畫（拔刀與納刀用不同 clip）。
- **位移**：使用 `DodgeConfigSO.speedCurve`（AnimationCurve，x = 正規化時間，y = 速度）× `distance`，不依賴 Root Motion，方便調手感；動畫只負責表現。
- **無敵幀**：`iFrameStart ≤ StateTime ≤ iFrameEnd`（秒，預設 0.05–0.25s ≈ 原作 6 → 12 幀左右）時 `Ctx.IsInvulnerable = true`。**刻意以時間而非 Animation Event 控制**：無敵幀是遊戲性核心數值，必須精確且能被「迴避性能」技能乘倍率。Exit 時務必清掉旗標。
- `BlocksStaminaRegen = true`。

| 條件 | → 目標 |
|---|---|
| `StateTime ≥ Dodge.cancelStart` 且 Buffer: `Dodge`（耐力足夠） | `DodgeRoll`（連滾） |
| `StateTime ≥ Dodge.cancelStart` 且拔刀且 Buffer: `Attack` / `Special` | `ChargeSlash` / `WideSlash` |
| `StateTime ≥ Dodge.cancelStart` 且納刀且 Buffer: `Attack` | `ChargeSlash`（拔刀斬） |
| 動畫結束 | 依 `IsWeaponDrawn` 回到對應 Locomotion |
| 結束時 `Stamina.IsDepleted` | `Exhausted` |
| 受擊（非無敵中） | `HitStagger` |

#### `AttackStateBase`（攻擊共通抽象類，ChargeSlash / WideSlash 繼承）
- 持有目前的 `AttackActionSO Action` 與 `int ChargeLevel`。
- **Enter**：扣耐力（大劍通常為 0）、CrossFade `Action.animStateName`、允許轉向直到 `Action.rotationLockNormalized`。
- **OnAnimEvent**：
  - `HitboxOn` → `Tracer.BeginTrace(BuildAttackContext())`
  - `HitboxOff` → `Tracer.EndTrace()`
  - `ResetHitList` → `Tracer.ResetHitList()`（多段攻擊用）
- **取消窗口**：每幀取 `Anim.NormalizedTime`，對 `Action.cancelWindows` 逐一比對；落在窗口內就 `TryConsume(window.allowed)`。命中時的 `followUps` 表決定轉去哪個狀態、帶哪個 SO。
- **Exit**：**一定呼叫 `Tracer.EndTrace()`**（被打斷時 Hitbox 不會殘留）。

#### `ChargeSlashState`（三段蓄力斬 + 過度蓄力）

> **解讀說明**：此處將「三段蓄力斬」解讀為「**一招蓄力斬，有 Lv1 / Lv2 / Lv3 三個蓄力段**」。原作的「蓄力斬 → 強蓄力斬 → 真蓄力斬」連段鏈，則以 `AttackActionSO.followUps` 串接實現，屬於同一個狀態類別重複使用、換 SO 即可；若你的意思是後者，架構不需變動，只需多建兩個 SO。

內部子階段（enum `Phase`）：

```
Windup ──▶ Charging ──(放開 Attack 或 到達 maxHold)──▶ Release ──▶ Recovery ──▶ 結束
              │
              └─ 每跨過一個門檻：ChargeLevel++，觸發閃光/音效事件（OnChargeLevelUp）
```

| 子階段 | 行為 |
|---|---|
| `Windup` | 抬劍動畫；可小幅轉向 |
| `Charging` | 播放蓄力 loop；`holdTime += Clock.DeltaTime`；依 `Action.chargeLevels[i].threshold` 計算等級；可依搖桿緩慢轉向（`chargeTurnSpeed`）。若進入時 `AttackHeld == false` 則直接跳 `Release`（Lv0） |
| **過度蓄力** | `holdTime > lastThreshold + Action.overchargeGrace` 時 `IsOvercharged = true`：自動出招，**倍率退回 `overchargeFallbackLevel`（預設 Lv2）**，並套用 `overchargeRecoveryPenalty`（後搖加長）。蓄力上限 `maxHoldTime` 到了也強制出招 |
| `Release` | CrossFade 對應等級的斬擊 clip（`chargeLevels[i].releaseStateName`），Hitbox 由 Animation Event 開關，頓幀時長取 `chargeLevels[i].hitstop` |
| `Recovery` | 依 `cancelWindows` 吃緩衝 |

| 條件 | → 目標 |
|---|---|
| Release 後取消窗口內 Buffer: `Attack` | `ChargeSlash`（`followUps.onAttack`，例如強蓄力斬） |
| 取消窗口內 Buffer: `Special` | `WideSlash` |
| 取消窗口內 Buffer: `Dodge` | `DodgeRoll` |
| Charging 中 Buffer: `Dodge` | `DodgeRoll`（中斷蓄力，可由 SO 旗標 `canDodgeWhileCharging` 開關） |
| 動畫結束 | `DrawnLocomotion` |
| 受擊 | `HitStagger` |

#### `WideSlashState`（橫掃）
- 非蓄力攻擊，`AttackStateBase` 的最簡實作；常用於蓄力斬之後的派生或起手。
- 取消窗口：`Attack → ChargeSlash（followUps.onAttack，例如強蓄力斬）`、`Dodge → DodgeRoll`；結束 → `DrawnLocomotion`；受擊 → `HitStagger`。

#### `HitStaggerState`（受擊硬直）
- **Enter(HitInfo)**：`Buffer.Clear()`、`Tracer.EndTrace()`、依 `hit.Reaction`（`Flinch` 小硬直 / `Knockback` 擊退 / `Knockdown` 倒地）選動畫與時長（`HitReactionConfig`）；擊退方向 = `hit.Direction`，以速度曲線位移。
- **不可取消**，除了 `Knockdown` 的起身段可吃 `Dodge`（受身翻滾）——緩衝在硬直後段才開始接受，所以玩家可以提早按。
- 結束 → 依 `IsWeaponDrawn` 回 Locomotion；硬直中再被打 → 重新進入 `HitStagger`（重置計時）。

#### `ExhaustedState`（喘氣硬直）
- 由耐力歸零觸發（見 5.3）。播放喘氣動畫，`duration`（預設 1.5s）內無法行動，只能極慢移動或不能移動（SO 設定）。
- 耐力在此狀態**立即開始恢復**（不套用恢復延遲）。
- 結束 → `SheathedLocomotion` / `DrawnLocomotion`；受擊 → `HitStagger`。

### 4.3 轉換總表

| 從 \ 指令 | Attack | Special | Dodge | Sheathe | 耐力歸零 | 受擊 |
|---|---|---|---|---|---|---|
| SheathedLocomotion | ChargeSlash（拔刀斬） | — | DodgeRoll | Unsheathe | Exhausted（衝刺中） | HitStagger |
| DrawnLocomotion | ChargeSlash | WideSlash | DodgeRoll | Sheathe | — | HitStagger |
| Unsheathe / Sheathe | — | — | DodgeRoll（窗口後） | — | — | HitStagger |
| DodgeRoll | ChargeSlash（窗口後） | WideSlash（拔刀，窗口後） | DodgeRoll（窗口後） | — | Exhausted（結束時） | HitStagger（非無敵） |
| ChargeSlash | ChargeSlash（followUp） | WideSlash | DodgeRoll | — | — | HitStagger |
| WideSlash | ChargeSlash（followUp） | — | DodgeRoll | — | — | HitStagger |
| HitStagger | — | — | DodgeRoll（倒地起身段） | — | — | HitStagger |
| Exhausted | — | — | — | — | — | HitStagger |

---

## 5. 模組三：耐力系統（`MH.Player.Stamina`）

### 5.1 `StaminaConfigSO`

| 欄位 | 預設 | 說明 |
|---|---|---|
| `maxStamina` | 100 | |
| `regenPerSecond` | 25 | |
| `regenDelay` | 0.6s | 最後一次消耗後多久開始恢復 |
| `sprintCostPerSecond` | 15 | |
| `exhaustedDuration` | 1.5s | 喘氣時間 |
| `exhaustedRegenMultiplier` | 1.5 | 喘氣中恢復倍率 |
| `allowActionWithPartialStamina` | true | 剩 10 點也能翻滾（扣到 0）——原作手感；false 則需足額 |

（翻滾消耗放在 `DodgeConfigSO.staminaCost = 25`，攻擊消耗放在 `AttackActionSO.staminaCost`，各自屬於動作本身。）

### 5.2 `StaminaSystem`（純 C# 類別，由 PlayerController 每幀 Tick）

| 成員 | 說明 |
|---|---|
| `float Current`、`float Max`、`float Normalized` | |
| `bool IsDepleted` | `Current <= 0` |
| `bool CanAfford(float cost)` | 依 `allowActionWithPartialStamina`：`Current > 0` 或 `Current >= cost` |
| `bool TrySpend(float cost)` | 成功則扣除、`_lastSpendTime = now`、若歸零觸發 `OnDepleted` |
| `void Drain(float amount)` | 持續消耗（衝刺），同樣更新 `_lastSpendTime` |
| `void Tick(float dt, bool regenBlocked, float regenMultiplier = 1)` | 若 `!regenBlocked && now - _lastSpendTime ≥ regenDelay` 則恢復 |
| `event Action<float, float> OnChanged`（current, max） | UI |
| `event Action OnDepleted` | |

### 5.3 喘氣觸發的責任歸屬

`StaminaSystem` **只發出 `OnDepleted` 事件，不切換狀態**。是否進入 `Exhausted` 由狀態決定：

- `SheathedLocomotion` 衝刺中 → 立刻切 `Exhausted`。
- `DodgeRoll` → 翻滾**做完**才切（不打斷動作本身）。
- 攻擊狀態 → 忽略（大劍攻擊不耗耐力；未來若有耗耐力招式，在 SO 設 `exhaustOnDeplete`）。

這樣耐力系統保持單純，也不會出現「翻滾到一半被喘氣打斷」的 bug。

---

## 6. 模組四：數據驅動招式（`MH.Data`）

### 6.1 `AttackActionSO`

```csharp
[CreateAssetMenu(menuName = "MH/Combat/Attack Action")]
public class AttackActionSO : ScriptableObject
```

| 分類 | 欄位 | 型別 | 說明 |
|---|---|---|---|
| 識別 | `actionId` | string | 除錯、存檔用 |
| 動畫 | `animStateName` | string | Animator 狀態名（OnValidate 時快取 `Animator.StringToHash`） |
| | `crossFadeDuration` | float | 預設 0.08s |
| | `animSpeed` | float | 播放速度倍率 |
| 傷害 | `motionValue` | float | 動作值（例：蓄力斬 Lv0 = 48） |
| | `hitReaction` | `HitReactionType` | 對目標造成的反應等級 |
| | `damageType` | enum | Sever / Blunt / Shot（大劍 = Sever） |
| 耐力 | `staminaCost` | float | 大劍為 0 |
| 蓄力 | `isChargeable` | bool | |
| | `chargeLevels` | `ChargeLevelData[]` | 見下表，Index 0 = 未蓄力 |
| | `overchargeGrace` | float | 最高段後還能維持多久不算過度蓄力（預設 0.35s） |
| | `overchargeFallbackLevel` | int | 過度蓄力時退回的等級（預設 2） |
| | `overchargeRecoveryPenalty` | float | 過度蓄力後搖額外秒數 |
| | `maxHoldTime` | float | 強制出招時間 |
| | `canDodgeWhileCharging` | bool | |
| 取消 | `cancelWindows` | `CancelWindow[]` | 見下表 |
| | `followUps` | `FollowUpTable` | `onAttack`、`onSpecial`：派生到哪個 `AttackActionSO` |
| 頓幀 | `hitstopDuration` | float | 未蓄力招式使用；蓄力招式以 `chargeLevels[i].hitstop` 為準 |
| | `hitstopTargetToo` | bool | 是否同時凍結目標 |
| 移動 | `useRootMotion` | bool | |
| | `rotationLockNormalized` | float | 此時間點之後不可轉向 |
| 鏡頭 | `cameraShake` | float | 命中時鏡頭震動強度（可選） |

**`ChargeLevelData`**（Serializable struct）

| 欄位 | 說明 |
|---|---|
| `threshold` | 達到此等級所需的按住秒數（Lv0=0、Lv1=0.6、Lv2=1.2、Lv3=1.8） |
| `damageMultiplier` | 乘在動作值上的倍率（例：1.0 / 1.2 / 1.6 / 2.1） |
| `motionValueOverride` | >0 時取代 `motionValue`（原作各段動作值不同時用） |
| `releaseStateName` | 該等級的斬擊動畫狀態名 |
| `hitstop` | 頓幀秒數（例：0.06 / 0.08 / 0.12 / 0.18，越高段越重） |
| `hitReactionOverride` | 高段可讓目標硬直等級更高 |

**`CancelWindow`**（Serializable struct）

| 欄位 | 說明 |
|---|---|
| `startNormalized` / `endNormalized` | 0–1，對應**目前播放 clip 的正規化時間**（使用正規化時間而非秒數：調整 `animSpeed` 時窗口會自動跟著縮放；頓幀凍結動畫時窗口也一起凍結） |
| `allowed` | `CommandMask` |

> 蓄力招式的取消窗口以 `Release` 段 clip 計算。

**`WeaponDataSO`**

| 欄位 | 說明 |
|---|---|
| `weaponName`、`attack`（攻擊力，Raw）、`affinity`（會心率，預留） | |
| `drawAttack` | 拔刀斬 `AttackActionSO` |
| `primaryAttack` / `specialAttack` | 拔刀狀態下 Attack / Special 的起手招式 |
| `weaponPrefab` | 模型 |
| `traceProfile` | 劍身寬厚（給 WeaponTracer 用）：`bladeThickness`、`bladeWidth` |

### 6.2 傷害公式（`DamageCalculator`，純函式）

```
最終傷害 = 武器攻擊力 × (動作值 / 100) × 蓄力倍率 × (肉質 / 100) × [會心修正，預留]
```

肉質（Hitzone）存在被命中的 `Hurtbox.hitzone`，讓魔物不同部位有不同承傷。

---

## 7. 模組五：精準碰撞判定（`MH.Combat`）

### 7.1 為什麼不用 `OnTriggerEnter`

- 大劍揮擊速度快，低幀率下 Trigger 會穿透（Tunneling）。
- 無法精準控制「哪幾幀是有效判定」。
- 進入事件無法區分「同一次揮擊」與「下一次揮擊」，容易一刀多次傷害。

### 7.2 `AnimationEventRelay`

Animation Event 只能呼叫 **Animator 所在 GameObject** 上的方法，因此在 Model 上放一個轉送器：

| 方法（給動畫事件呼叫） | 轉送 |
|---|---|
| `HitboxOn()` / `HitboxOff()` | → `PlayerController.OnAnimEvent(AnimEventType.HitboxOn/Off)` → 當前狀態 |
| `ResetHitList()` | 多段攻擊 |
| `WeaponToHand()` / `WeaponToBack()` | 拔刀/收刀模型切換 |
| `Footstep()` | 音效（預留） |

使用 `AnimEventType` enum（Animation Event 的 Int 參數）作為單一入口 `Fire(int)` 也可以，減少字串拼錯風險。

### 7.3 `WeaponTracer`（掛在武器上）

| 欄位 | 說明 |
|---|---|
| `Transform[] tracePoints` | 劍根 → 劍尖，建議 5 個 |
| `LayerMask hurtboxMask` | `EnemyHurtbox` |
| `float maxStepDistance` | 子步長上限（預設 0.15m），超過就插值補樣 |
| `Collider[] _results`（容量 16） | 非配置查詢緩衝 |
| `Vector3[] _prevPositions` | 上一幀各採樣點位置 |
| `HitList _hitList` | |
| `AttackContext _ctx` | 本次揮擊資料 |
| `bool IsTracing` | |
| `bool debugDraw` | Gizmos 顯示掃描盒，殘留 0.5s |

**流程**

```
BeginTrace(ctx)  → _hitList.Clear(); 記錄 _prevPositions = 當前位置; IsTracing = true
LateUpdate()     → 若 IsTracing 且角色未處於頓幀：
                     for 每個相鄰採樣點區段 (i, i+1):
                       移動距離 d = max(|p_i - prev_i|, |p_{i+1} - prev_{i+1}|)
                       substeps = ceil(d / maxStepDistance)
                       for s in 1..substeps:   // 在上一幀與本幀的劍姿之間插值
                         a = Lerp(prev_i,   p_i,   s/substeps)
                         b = Lerp(prev_i+1, p_i+1, s/substeps)
                         center = (a+b)/2; rot = LookRotation(b - a, 刀刃法線)
                         halfExtents = (bladeThickness/2, bladeWidth/2, |b-a|/2)
                         n = Physics.OverlapBoxNonAlloc(center, halfExtents, _results, rot,
                                                        hurtboxMask, QueryTriggerInteraction.Collide)
                         處理 _results[0..n)
                     _prevPositions = 當前位置
EndTrace()       → IsTracing = false
```

- 使用 **LateUpdate**：Animator 在 Update 後評估骨架，LateUpdate 才拿得到本幀最終劍的位置。
- 插值子步保證高速揮擊或低幀率時也不會漏判。

**命中處理**

```
hurtbox = col.GetComponent<Hurtbox>()（或以 Collider→Hurtbox 字典快取）
owner   = hurtbox.Owner          // IDamageable
if owner == 自己 或 !_hitList.TryAdd(owner): continue
hitInfo = DamageCalculator.Build(_ctx, hurtbox, 命中點, 方向)
owner.ReceiveHit(hitInfo)
HitstopService.Request(attackerClock, targetClock, ctx.hitstop)
OnHit?.Invoke(hitInfo)   // 特效、鏡頭震動、音效
```

### 7.4 `HitList`

| 成員 | 說明 |
|---|---|
| `HashSet<IDamageable> _hit` | 以**受擊者本體**為鍵，而非 Collider——魔物有多個 Hurtbox（頭、腹、尾），同一刀只能打中同一隻魔物一次 |
| `bool TryAdd(IDamageable)` | 第一次回傳 true |
| `void Clear()` | 新揮擊開始或 `ResetHitList` 事件 |

同一幀若同時掃到同一隻魔物的多個部位：先收集本幀所有候選，依**距離劍軌跡起點最近**（或肉質最高，SO 可選）挑一個部位結算，結果更穩定。

### 7.5 `Hurtbox` / `DamageReceiver`

**`Hurtbox`**：`IDamageable Owner`、`string partId`、`float hitzone`（肉質 0–100）、`bool isWeakPoint`。掛在 Trigger Collider 上，本身不寫任何 `OnTrigger*`。

**`DamageReceiver : IDamageable`**（角色根）：
- `void ReceiveHit(in HitInfo hit)`：
  - 玩家：若 `PlayerContext.IsInvulnerable` → 忽略（可觸發「完美迴避」事件預留）；否則扣血、`Machine.ForceHit(hit)`。
  - 敵人：扣血、累積部位耐久（預留）。
- `event Action<HitInfo> OnDamaged`。

### 7.6 頓幀（`HitstopService` + `LocalClock`）

- `LocalClock`：`float TimeScale`、`float DeltaTime => Time.deltaTime * TimeScale`；`Freeze(duration)` 期間 `TimeScale = 0`，用 `Time.unscaledDeltaTime` 倒數。
- 凍結時同步 `animator.speed = 0`，解凍後還原原本的 `animSpeed`。
- `HitstopService.Request(attacker, target, duration)`：重複請求時取較長者，不疊加。
- 因為所有狀態計時都用 `Ctx.Clock.DeltaTime`、取消窗口用正規化時間，頓幀期間整套邏輯自然暫停，**不需要任何狀態寫特例**。

---

## 8. 單幀執行順序

| 順序 | 系統 | 說明 |
|---|---|---|
| 1 | Input System | 事件 → `InputBuffer.Push` |
| 2 | `PlayerController.Update` | `Clock.Tick` → `Buffer.Prune` → `StateMachine.Tick`（狀態讀輸入、吃緩衝、決定轉換、設定 Motor 期望速度） → `Stamina.Tick` |
| 3 | `PlayerMotor` | 套用移動（`CharacterController.Move`） |
| 4 | Animator | 評估骨架、觸發 Animation Events → Relay → 狀態 |
| 5 | `WeaponTracer.LateUpdate` | 軌跡採樣、命中、頓幀請求 |
| 6 | 鏡頭 `LateUpdate` | 跟隨（Script Execution Order 排在 Tracer 之後） |

建議 Script Execution Order：`PlayerInputReader (-100)` → `PlayerController (0)` → `WeaponTracer (100)` → `ThirdPersonCameraRig (200)`。

---

## 9. 除錯工具（隨各模組一起實作）

- **State HUD**（OnGUI 或 UI Toolkit）：目前狀態、子階段、StateTime、蓄力等級、IsInvulnerable、耐力、緩衝內容（含剩餘有效時間）、最近 16 次轉換。
- **Hitbox Gizmos**：掃描盒以綠色殘留 0.5 秒，命中時變紅。
- **慢動作切換**：`F1` 切換 `Time.timeScale = 0.25`（只在 Editor / Development Build），用來檢查無敵幀與取消窗口。

---

## 10. 實作路線

| 階段 | 內容 | 依賴 |
|---|---|---|
| **Day 1-2** | `MH_Controls.inputactions`、`PlayerInputReader`（先不接緩衝）、`PlayerMotor`、`SheathedLocomotionState` 的移動/衝刺（可先用最小版狀態機）、`ThirdPersonCameraRig`、`PlayerLocomotionConfigSO` | — |
| Day 3 | `Core/StateMachine`、`PlayerState`、`PlayerContext`、`PlayerController` 正式化；`StaminaSystem` + `ExhaustedState` | Day 1-2 |
| Day 4 | `InputBuffer` + `DodgeRollState`（無敵幀、連滾） | Day 3 |
| Day 5 | `AttackActionSO`、`WeaponDataSO`、Unsheathe / Sheathe / DrawnLocomotion | Day 3 |
| Day 6-7 | `ChargeSlashState`、`WideSlashState`、取消窗口 | Day 4-5 |
| Day 8 | `WeaponTracer`、`HitList`、`Hurtbox`、`DamageReceiver`、訓練木樁 | Day 6 |
| Day 9 | `HitstopService`、`HitStaggerState`、鏡頭震動 | Day 8 |

---

## 11. 待確認事項

1. **鏡頭方案**：`Packages/manifest.json` 中目前**沒有安裝 Cinemachine**。選項：
   - (A) 安裝 Cinemachine 3.x（`CinemachineCamera` + `OrbitalFollow` + `RotationComposer` + `InputAxisController`），之後做鎖定、震動較省力——**建議**。
   - (B) 自寫 `ThirdPersonCameraRig`（球座標環繞 + SphereCast 防穿牆），完全可控、沒有額外依賴。
2. **角色控制器**：建議 `CharacterController`（動作遊戲手感穩定、不受物理推擠）；若需要被魔物物理推開，再改 Kinematic Rigidbody。
3. **動畫素材**：目前沒有角色模型 / 動畫。原型期可先用 Mixamo 或 Unity 的 Starter Assets 人形動畫做替身，攻擊動畫的 Animation Event 之後再補。
4. **「三段蓄力斬」的解讀**：見 4.2 ChargeSlash 說明（Lv1-3 蓄力段 vs. 蓄力斬→強蓄力→真蓄力連段），架構都支援，只差 SO 數量。
5. **動畫觸發方式**：需求中提到「動畫觸發器名稱」，本文件改為存 **Animator 狀態名並用 CrossFade 播放**。原因：Trigger 在快速取消、緩衝輸入時常殘留成「下一次多觸發一次」的 bug，且需要在 Animator 中畫大量轉換線。若你偏好 Trigger，`animStateName` 欄位可直接改名為 `animTrigger`，其他設計不受影響。

---

## 12. 實作紀錄

### Day 1（2026-12-02）— 移動、翻滾、鏡頭、狀態機骨架

| 已實作 | 檔案 |
|---|---|
| 泛型狀態機（延遲轉換、允許自我轉換） | `Core/StateMachine/IState.cs`、`StateMachine.cs` |
| 角色本地時鐘（頓幀預留） | `Core/Time/LocalClock.cs` |
| 指令與輸入緩衝（0.2s、優先序、消費時作廢更舊指令） | `Input/CommandType.cs`、`BufferedCommand.cs`、`InputBuffer.cs` |
| 輸入讀取（鍵鼠 + 手把，游標鎖定） | `Input/PlayerInputReader.cs` |
| Config SO | `Data/PlayerLocomotionConfigSO.cs`、`DodgeConfigSO.cs`、`InputBufferConfigSO.cs` |
| 玩家組裝根、Context、Motor | `Player/PlayerController.cs`、`PlayerContext.cs`、`PlayerMotor.cs` |
| 狀態：SheathedLocomotion（Idle/Walk/Jog/Sprint）、DodgeRoll（無敵幀、連滾） | `Player/States/*` |
| 自製第三人稱鏡頭（環繞、防穿牆、鎖定 / 回正） | `Camera/ThirdPersonCameraRig.cs`、`LockOnTarget.cs` |
| 除錯 HUD（F1 慢動作、F2 隱藏） | `Debug/PlayerDebugHUD.cs` |
| 一鍵建立測試場景 | `Editor/Day1SceneSetup.cs`（選單 **MH ▸ Day 1 ▸ Build Test Scene**） |

**與原設計的差異 / 決定**

- **鏡頭**：採方案 (B) 自寫 `ThirdPersonCameraRig`，不需安裝套件。之後若改 Cinemachine 3，只需替換此元件。
- **Input Actions**：Day 1 在 `PlayerInputReader.BuildActions()` 以程式碼建立 Action，免去 `.inputactions` 資產與 C# 產生步驟；之後換成 `MH_Controls.inputactions` 時對外 API 不變。
- **組件**：新增 `MH.Runtime.asmdef`（引用 `Unity.InputSystem`）與 `Editor/MH.Editor.asmdef`。
- **聚焦鍵**：`Q / LB` 一鍵兩用——有目標時切換鎖定，沒有目標時鏡頭回正到角色背後。
- 耐力尚未接上：翻滾暫不扣耐力（`DodgeConfigSO.staminaCost` 已預留，Day 3 接 `StaminaSystem`）。

### Day 2（2026-12-02）— 耐力、拔刀/收刀、招式資料、蓄力斬 / 橫掃

| 已實作 | 檔案 |
|---|---|
| 耐力系統（衝刺持續消耗、翻滾一次消耗、恢復延遲、可部分耐力翻滾） | `Data/StaminaConfigSO.cs`、`Player/Stamina/StaminaSystem.cs` |
| 喘氣硬直（衝刺歸零立即喘、翻滾做完才喘；喘氣中立即加速恢復） | `Player/States/ExhaustedState.cs` |
| 招式資料 | `Data/AttackActionSO.cs`（含 `ChargeLevelData`、`CancelWindow`、`PlaceholderSwing`）、`Data/WeaponDataSO.cs`、`Combat/HitReactionType.cs` |
| 拔刀 / 收刀 / 拔刀移動（拔刀中按衝刺自動收刀） | `UnsheatheState.cs`、`SheatheState.cs`、`DrawnLocomotionState.cs` |
| 攻擊共通：Release 段、踏步、取消窗口、派生、過度蓄力延後 | `AttackStateBase.cs` |
| 三段蓄力斬（Lv1–3、過度蓄力退回 Lv2 + 後搖延長、蓄力中可翻滾） | `ChargeSlashState.cs` |
| 一般攻擊（橫掃，以及任何不可蓄力的 SO） | `WideSlashState.cs` |
| 膠囊替身大劍（程式化揮劍、蓄力變色） | `Player/WeaponPoseDriver.cs` |
| 一鍵建立大劍資產與模型 | `Editor/Day2GreatswordSetup.cs`（選單 **MH ▸ Day 2 ▸ Setup Greatsword**） |

**派生鏈（暫定）**：`拔刀攻擊 / 蓄力斬 ─(Special)→ 橫掃 ─(Attack)→ 強蓄力斬 ─(Special)→ 橫掃 …`。
「真蓄力斬」需要「鐵山靠（Tackle，帶霸體）」才能接，排在 Hitbox 與受擊完成之後。

**與原設計的差異 / 決定**

- **攻擊時間軸目前以 `AttackActionSO.duration` 驅動**（沒有動畫）。取消窗口仍是正規化時間，之後接上 Animator 時改讀 `normalizedTime` 即可，SO 不需改。
- **過度蓄力懲罰**：取消窗口與結束時間整體延後 `overchargeRecoveryPenalty` 秒。
- **取消窗口的指令過濾**：無派生招式或耐力不足的指令不會被消費，留在緩衝內自然過期。
- 招式數值（MV、蓄力門檻、倍率、頓幀）為暫定值，等 Hitbox 上線後依手感調整。
- 攻擊目前只印出「預估傷害」（攻擊力 × MV/100 × 蓄力倍率，肉質 100），實際命中在 Day 3。

**下一批（Day 3）**：`WeaponTracer`（軌跡採樣 + `OverlapBox`）、`HitList`、`Hurtbox`、`DamageReceiver`、訓練木樁受擊、`HitstopService`、`HitStaggerState`。

### Day 3–5（2026-12-02）— 判定、頓幀、受擊、木樁、鐵山靠 / 真蓄力斬

| 已實作 | 檔案 |
|---|---|
| 受擊介面、命中資料、本地時鐘擁有者 | `Combat/IDamageable.cs`（`IDamageable`、`IClockOwner`）、`Combat/HitInfo.cs`（`AttackContext`、`HitInfo`） |
| Hurtbox（Trigger、肉質、弱點；Collider → Hurtbox 靜態查表） | `Combat/Hurtbox.cs` |
| 血量與受擊入口（HitFilter 可拒絕 / 減傷） | `Combat/DamageReceiver.cs` |
| 武器軌跡採樣：上一幀 ↔ 本幀劍姿插值子步 + `OverlapBoxNonAlloc`；同幀多部位取肉質最高 | `Combat/WeaponTracer.cs`、`Combat/HitList.cs` |
| 傷害公式（攻擊力 × MV × 蓄力倍率 × 肉質 × 會心） | `Combat/DamageCalculator.cs` |
| 頓幀（凍結雙方 LocalClock）、表現層事件 | `Combat/HitstopService.cs`、`Combat/CombatEvents.cs` |
| 受擊硬直：小硬直 / 擊退 / 倒地（倒地無敵、受身翻滾） | `Data/HitReactionConfigSO.cs`、`Player/States/HitStaggerState.cs` |
| 無敵幀迴避、霸體不硬直 + 減傷、力盡後回滿（原型） | `Player/PlayerController.cs`（`FilterIncomingHit`、`HandleDamaged`） |
| 判定時間軸、霸體區間、蓄力連段 | `Data/AttackActionSO.cs`（`hitWindows`、`hyperArmor*`、`followUpOnSpecialWhileCharging`、`chainNextCharge`、`usesChargeChain`） |
| 攻擊狀態：時間軸 HitboxOn/Off、Animation Event 入口、霸體、連段派生 | `AttackStateBase.cs`、`ChargeSlashState.cs` |
| Animation Event 轉送器（之後接 Animator 用） | `Player/AnimationEventRelay.cs` |
| 訓練木樁（閃白、晃動、連段統計）與反擊（預警圈、反應循環） | `Enemy/DummyController.cs`、`Enemy/DummyAttacker.cs` |
| 命中鏡頭震動、浮動傷害數字、HUD（HP、霸體、木樁面板、F3） | `Camera/ThirdPersonCameraRig.cs`、`Debug/DamageNumberDisplay.cs`、`Debug/PlayerDebugHUD.cs` |
| 一鍵設定 | `Editor/Day3CombatSetup.cs`（**MH ▸ Day 3 ▸ Setup Combat**、**MH ▸ Rebuild Full Test Scene**） |

**大劍連段（目前）**

```
拔刀攻擊 / 蓄力斬 ──(蓄力中 Special)──▶ 鐵山靠【霸體】 ──(Attack)──▶ 強蓄力斬
強蓄力斬          ──(蓄力中 Special)──▶ 鐵山靠【霸體】 ──(Attack)──▶ 真蓄力斬（兩段命中）
任一蓄力斬 ──(後搖 Special)──▶ 橫掃 ──(Attack)──▶ 強蓄力斬
```

**設計決定**

- **判定觸發的雙軌制**：`PlayerController.useAnimationEvents = false`（目前）時，由 `AttackActionSO.hitWindows` 的正規化時間觸發 HitboxOn/Off；接上 Animator 後勾選此項，改由 `AnimationEventRelay` 觸發，SO 的時間軸自動停用。兩者走同一個 `OnAnimEvent` 入口。
- **多段攻擊**：每個 `hitWindow` 開始時都會 `BeginTrace`（清空 HitList），所以真蓄力斬的兩段可以各打中一次；`motionValueScale` 分配每段 MV。
- **頓幀**：命中時凍結攻擊者與目標的 `LocalClock`。玩家的狀態、位移、揮劍、判定全部停住；鏡頭與 UI 不受影響，木樁的反擊也會一起停。
- **無敵幀 / 霸體在 `DamageReceiver.HitFilter` 處理**：無敵 → 拒絕（顯示「迴避!」）；霸體 → 傷害 × `hyperArmorDamageScale`，且 `CanBeInterrupted` 回傳 false 不進硬直。
- **Layer**：設定工具自動建立 `PlayerHurtbox`、`EnemyHurtbox`。武器只查 `EnemyHurtbox`、木樁反擊只查 `PlayerHurtbox`；若 Layer 建立失敗則退回 Everything，靠 `Hurtbox.TryGet` 過濾。
- 傷害數字、HUD 以 OnGUI 實作（不依賴 TextMeshPro），屬除錯用途，正式 UI 之後再做。

**後續候選（尚未排入）**：Animator 與真實角色動畫接入、魔物 AI（行為樹 / 狀態機重用 `StateMachine<TId,TState>`）、部位破壞、斬味、鎖定時的移動視角調整、正式 UI。

### Day 6（2026-12-02）— 角色動畫接入（Mixamo）

| 已實作 | 檔案 |
|---|---|
| 動畫槽位表（移動 / 拔收刀 / 翻滾 / 受擊 / 每招攻擊的 clip 與截段、蓄力停格） | `Data/PlayerAnimationSetSO.cs`（`AttackAnimEntry`） |
| Animator 包裝：CrossFade、拉伸播放（ActionSpeed）、蓄力停格 / 續播、頓幀凍結 | `Player/PlayerAnimator.cs`（`AnimStates`） |
| 武器依拔刀狀態掛手骨 / 背上，偏移存於 WeaponDataSO（Play 中可 Capture） | `Player/WeaponSocketSwitcher.cs`、`Data/WeaponDataSO.cs` |
| 所有狀態播放對應動畫；有動畫時關閉程式化揮劍 / 翻滾旋轉 / 受擊傾倒 | `Player/States/*`、`WeaponPoseDriver.PlaceholderEnabled`、`PlayerContext.Anim / Visual` |
| Mixamo 管線：匯入設定 → 自動對應 → 產生 Animator → 套用模型 | `Editor/Animation/*`（選單 **MH ▸ Animation**） |
| 判定時間軸預覽（Scene 擺姿勢、就地設定 Hit / 蓄力停格、Sync Duration） | `Editor/Animation/AttackTimelineWindow.cs` |
| 下載清單與操作步驟 | 專案根目錄 `MIXAMO_SETUP.md` |

**設計決定**

- **遊戲邏輯時間為主，動畫被拉伸配合**（`ActionSpeed` = 動畫段長度 / 邏輯時間）。好處：判定、取消、霸體、頓幀全部不用改；換動畫不會改變手感數值。需要原速時用 Attack Timeline 的 Sync Duration。
- **單支 clip 做蓄力**：`clipStart → chargeHold` 為舉劍（拉伸到 windupDuration），蓄力中停格，Release 段 = `chargeHold → clipEnd`。`AttackAnimEntry.ReleaseToClip()` 是執行期與預覽視窗共用的對應函式，保證兩邊一致。
- **Root Motion 全部 Bake Into Pose**，位移仍由 PlayerMotor 負責（翻滾曲線、出招踏步），與膠囊時代行為完全相同。
- **雙模式**：`PlayerController.playerAnimator` 有值 → 動畫模式；留空 → 膠囊替身模式。兩者共用全部狀態程式碼（`Ctx.Anim?.Xxx` / `Ctx.Visual` 為 null 時自動略過）。
- Animator Controller 由工具「就地重建」（保留 GUID），不手動編輯；狀態名 = `AnimStates` 常數或 `actionId`。

### Day 7（2026-12-02）— 第一隻怪物「岩顎龍」（原創、方塊替身）

| 已實作 | 檔案 |
|---|---|
| 怪物資料：移動、感知、思考節奏、招式表、憤怒、部位（硬直 / 倒地 / 破壞） | `Data/MonsterDataSO.cs`（`MonsterPartData`） |
| 招式資料：使用條件（距離 / 角度 / 冷卻 / 權重）、Windup / Active / Recover、前衝 / 旋轉、判定（部位軌跡 / 球形）、傷害與反應 | `Data/MonsterAttackSO.cs` |
| 組裝根：受傷 → 部位事件 / 憤怒 / 討伐、重生 | `Monster/MonsterController.cs`、`MonsterContext.cs` |
| AI 狀態機（沿用 `StateMachine<TId,TState>`）：Idle → Roar → Chase ⇄ Attack、Flinch、Down、Dead | `Monster/MonsterState.cs`、`Monster/States/*` |
| 部位累積傷害（門檻成長、腳 = 倒地、破壞隱藏物件） | `Monster/MonsterPartTracker.cs` |
| 移動（CharacterController）與程式化動作（脖子 / 尾巴 / 四足步態 / 翻倒 / 眼睛顏色） | `Monster/MonsterMotor.cs`、`Monster/MonsterPoseDriver.cs` |
| 怪物除錯面板（F4 重生、F5 暫停 AI） | `Debug/MonsterDebugHUD.cs` |
| 一鍵生成 | `Editor/Day7MonsterSetup.cs`（**MH ▸ Day 7 ▸ Spawn Monster**；Rebuild Full Test Scene 也會生成） |

**岩顎龍規格（預設值，皆在 `Assets/Data/Monsters/Rockjaw/` 調整）**

| 部位 | 肉質 | 硬直門檻 | 特殊 |
|---|---|---|---|
| 頭 | 70（弱點） | 160 | 累積 380 破壞（角斷） |
| 身體 | 40 | 320 | |
| 尾巴（兩節） | 35 | 200 | 累積 330 斬斷（第二節消失） |
| 前腳 / 後腳 | 45 | 230 | 硬直改為**倒地 4 秒** |

| 招式 | 條件 | 判定 | 傷害 / 反應 |
|---|---|---|---|
| 咬擊 Bite | 0–5.5 m、正面 35° | 頭部軌跡 + 前衝 | 28 / 擊退 |
| 甩尾 TailSpin | 0–6.5 m、側後方 50–180° | 尾巴軌跡 + 原地轉 360° | 32 / 倒地 |
| 衝撞 Charge | 7–24 m、正面 25° | 身體軌跡 + 13 m/s 直衝 | 40 / 倒地 |
| 咆哮 Roar | 發現獵人、進入憤怒時 | 半徑 9 m 球形 | 0 / 小硬直（定身） |

**設計決定**

- **怪物攻擊判定直接沿用玩家的 `WeaponTracer`**：頭、尾、身體各一組採樣點，甩尾轉一圈的軌跡會被完整插值，不會漏判；攻擊者時鐘凍結（被頓幀）時判定一起停。
- **出招後的發呆（pauseAfterAttack）與 Recover 是給獵人的破綻**，憤怒時發呆與冷卻都乘上 0.6。
- **硬直以「部位累積傷害」判定**，不是單次傷害；門檻每次乘 1.3。咆哮期間不會被打斷（`canBeFlinched = false`）。
- 傷害 0 的命中（咆哮）只造成反應，不扣血、不顯示傷害數字。
- 方塊外型與 `MonsterPoseDriver` 是替身；換成真模型時，比照獵人以 Animator 取代 PoseDriver，判定 / AI / 資料不變。

### Day 8（2026-12-02）— 怪物模型：Asset Store「Dragon for Boss Monster : HP」

| 已實作 | 檔案 |
|---|---|
| 怪物外觀抽象層（AI 不關心是方塊還是模型） | `Monster/IMonsterVisual.cs`（`MonsterPoseDriver` 與 `MonsterAnimator` 皆實作） |
| 怪物動畫：Locomotion BlendTree、攻擊三段拉伸（預備 / 出手 / 收招）、衝撞改播跑步、硬直 / 倒地 / 死亡、頓幀凍結、根骨骼水平位移歸零 | `Monster/MonsterAnimator.cs` |
| 怪物動畫槽位（每招的 clip 與出手區間） | `Data/MonsterAnimationSetSO.cs` |
| 一招可同時啟用多個部位判定（`tracerName = "LimbL,LimbR"`） | `Monster/States/MonsterAttackState.cs` |
| 揮擊偵測支援 Generic 骨架（改用骨骼旋轉曲線） | `Editor/Animation/SwingDetector.cs` |
| 一鍵生成龍：動畫 Loop 設定、材質轉 URP、資料 / 動畫表 / Animator、縮放、依骨骼自動建 Hurtbox 與攻擊判定 | `Editor/Monster/DragonMonsterSetup.cs`（**MH ▸ Monster ▸ Spawn Dragon**） |

**兩隻龍的招式（預設值，資料在 `Assets/Data/Monsters/<Key>/`）**

| 夢魘角龍 Nightmare | 動畫 | 判定 | 反應 |
|---|---|---|---|
| NM_Bite | Basic Attack | 頭 | 擊退 |
| NM_Claw | Claw Attack | 雙前肢 | 倒地 |
| NM_HornCharge | Horn Attack（預備 / 收招）+ run（衝刺中） | 頭 + 身體 | 倒地 |
| NM_TailSweep | Claw Attack + 轉身 300° | 尾 | 倒地 |
| 咆哮 | scream | 球形 ~10 m | 定身 |

| 恐懼飛龍 TerrorBringer | 動畫 | 判定 | 反應 |
|---|---|---|---|
| TB_Bite | Basic Attack | 頭 | 擊退 |
| TB_WingClaw | AttackWingClaw | 雙翼 | 倒地 |
| TB_FlameBreath | Flame Attack | 前方球形 | 倒地 |
| TB_TailSweep | AttackWingClaw + 轉身 | 尾 | 倒地 |

**設計決定**

- **AI 時間軸為主，動畫配合**：首次生成時，招式的 Windup / Active / Recover 直接取自動畫（出手區間由 `SwingDetector` 偵測），所以預設是原速播放；之後在 SO 改時間，動畫會自動拉伸。
- **Hurtbox / 攻擊判定掛在骨骼上**，依骨骼鏈自動產生（長度 = 骨骼間距，粗細 = 模型高度比例），跟著動畫動。
- **原素材不修改**：材質轉 URP 時另存複本到 `Data/Monsters/<Key>/Materials`；只改了動畫匯入的 Loop 設定。
- 原本的方塊岩顎龍保留（`MonsterPoseDriver`），三隻怪物可同時存在，方便比較。

### Day 9（2026-12-03）— 清除替身、修正動畫位移與龍浮空、狩獵流程、正式 HUD

| 已實作 | 檔案 |
|---|---|
| 移除方塊・圓球替身（舊地板 / 柱子 / 木樁 / 膠囊）；大劍改為程式產生網格 | `Editor/Cleanup/PlaceholderCleanup.cs`（**MH ▸ Cleanup ▸ Remove Placeholder Primitives**）、`Editor/Cleanup/GreatswordMeshFactory.cs` |
| 跑步瞬移修正：Mixamo 動畫水平位移不再 Bake Into Pose（由 applyRootMotion = false 捨棄） | `Editor/Animation/MixamoImportTool.cs`、`Art/Hunter/*.fbx.meta` |
| 龍浮空修正：模型原點（腳底）對齊 CharacterController 底部，同獵人做法 | `Editor/Monster/MonsterGrounding.cs`（**MH ▸ Monster ▸ Ground Monsters**） |
| 狩獵流程：開場 → 計時 → 力盡運送回營地 → 討伐 / 時間到 / 力盡 3 次 → 結算 → 重新開始 | `Hunt/HuntManager.cs`、`Data/HuntQuestSO.cs` |
| 怪物逃跑（血量 60% / 30% 換區域，到達後回到「未發現」待機） | `Monster/States/MonsterRetreatState.cs`、`MonsterController.RequestRetreat` |
| 正式 HUD（uGUI 執行時建立）：體力（紅色殘影）、耐力、剩餘時間、力盡次數、蓄力段數、標題、提示、黑幕 | `Hunt/HuntHUD.cs` |
| 一鍵設定 | `Editor/Hunt/HuntSetup.cs`（**MH ▸ Hunt ▸ Setup Hunt In Current Scene**） |

**設計決定**

- 狩獵模式下 `PlayerController.AutoRevive`、`MonsterController.AutoRespawn` 由 HuntManager 關閉；不放 HuntManager 的測試場景維持原型行為（原地復活、怪物重生）。
- 不顯示怪物血條（同正作）；除錯面板預設隱藏，F2 開關（玩家 + 怪物一起）。
- HUD 文字暫用 legacy `UnityEngine.UI.Text` + 系統中文字型（微軟正黑體），因為專案尚未匯入 TextMeshPro Essentials；之後要換 TMP 只需改 `HuntHUD.Label()`。
- 逃跑路線是直線跑向目的地；被樹木 / 岩石卡住 4 秒就在原地重新待機（之後可改用 NavMesh）。

### Day 10（2026-12-03）— 打擊感

| 已實作 | 檔案 |
|---|---|
| 命中：火花（拉伸粒子）、血花、閃光、打擊音（Lv2 以上或弱點 / 會心改重擊音），弱點 / 會心多一聲金屬響 | `Feedback/HitFeedback.cs` |
| 獵人受擊特效與悶響；揮劍風切聲（判定開始時）；蓄力升段音（每段升小三度）+ 劍尖閃光 | `Feedback/HitFeedback.cs` |
| 魔物咆哮：吼聲、預備結束時地面雙層衝擊波 + 鏡頭震動；部位破壞：大量碎片 + 碎裂聲 | `Feedback/HitFeedback.cs` |
| 刀光：判定期間記錄劍根→劍尖，弧形插值成漸隱帶狀網格，顏色隨蓄力段數 | `Feedback/SwordTrail.cs`、`WeaponTracer.TracePoints` |
| 原型音效（numpy 合成）與衝擊波貼圖 | `Audio/SFX/*.wav`、`Art/FX/FX_Ring.png` |
| 一鍵設定（材質、[Feedback] 物件） | `Editor/Feedback/FeedbackSetup.cs`；**MH ▸ Hunt ▸ Setup Hunt** 也會執行 |

**設計決定**

- 表現層只聽 `CombatEvents.HitLanded` 與輪詢狀態（揮劍、蓄力、咆哮），不改任何遊戲邏輯；拿掉 `[Feedback]` 遊戲照常運作。
- 粒子用 4 個常駐 ParticleSystem + `Emit(EmitParams)`，不每次 Instantiate。
- 材質是資產並由場景引用，打包時 URP Particles 著色器不會被剝除。
- 音效是替身：換正式素材時直接覆蓋 `Assets/Audio/SFX/` 下的同名檔案即可。

### Day 11（2026-12-03）— 道具：回復藥

| 已實作 | 檔案 |
|---|---|
| 道具資料：回復量、分幾秒回完、使用時間、生效時間點、使用中移速、攜帶上限 | `Data/ItemSO.cs`（`Assets/Data/Items/Item_Potion`、`Item_MegaPotion`） |
| 道具欄：數量、選擇、持續回復（HoT，多瓶疊加） | `Player/Items/PlayerInventory.cs` |
| 喝藥狀態：只能慢走、不能攻擊 / 翻滾、可被打斷（生效前被打 = 白喝） | `Player/States/UseItemState.cs` |
| 輸入：R / 十字↑ 使用（緩衝指令 `UseItem`）、Z・C / 滾輪 / 十字←→ 切換 | `Input/PlayerInputReader.cs`、`Input/CommandType.cs` |
| 拔刀中按使用 → 自動收刀，收完立刻喝（1.5 秒內有效） | `DrawnLocomotionState`、`SheathedLocomotionState`、`PlayerContext.PendingItemUseTime` |
| HUD：右下道具欄（圖示色塊、數量、前後道具、使用進度）、體力條淡綠色預覽即將回復的量、無法使用的原因 | `Hunt/HuntHUD.cs` |
| 喝藥音效、回復音效與綠色光點 | `Feedback/HitFeedback.cs`、`Audio/SFX/SFX_Item_*.wav` |
| 可選的喝藥動畫槽位（Mixamo「Drinking」） | `PlayerAnimationSetSO.drink`、`AnimatorControllerBuilder`、`AnimationSetAutoFill` |
| 一鍵設定 | `Editor/Items/ItemSetup.cs`（**MH ▸ Items ▸ Setup Items**；**MH ▸ Hunt ▸ Setup Hunt** 也會執行） |

**設計決定**

- 道具在使用動作「開始」時就扣掉，`effectDelay` 後才生效（同原作的風險：在怪物面前喝藥會被打斷）。
- 體力全滿時不能喝（避免誤按浪費）。
- 切換道具不經過輸入緩衝（任何狀態都能切），使用則走緩衝，由移動狀態決定能否執行。

