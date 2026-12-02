# MH_Prototype

魔物獵人風格的 3D 動作遊戲原型（Unity）。第一把武器是**大劍**，地圖是叢林，目標是一隻龍。

> 原型開發中，畫面與數值都還會大幅調整。

## 目前內容

- **大劍**：拔刀斬、三段蓄力斬（過度蓄力會退段）、橫掃、鐵山靠（蓄力中派生）、真蓄力斬連段
- **獵人**：移動 / 衝刺、翻滾（無敵幀）、耐力與力竭、受擊硬直 / 擊退 / 倒地、霸體
- **戰鬥手感**：武器軌跡判定（不漏判）、頓幀、鏡頭震動、肉質與弱點、會心
- **魔物**：夢魘角龍（Nightmare）、恐懼飛龍（Terror Bringer）
  - 部位累積傷害：硬直、倒地（腳）、部位破壞
  - 憤怒、咆哮、多種招式（咬擊、爪擊、角衝、甩尾、火焰吐息）
  - 血量 60% / 30% 時逃跑換區域
- **狩獵流程**：開場 → 限時 50 分 → 力盡運送回營地（3 次失敗）→ 討伐 → 結算 → 重新挑戰
- **HUD**：體力 / 耐力條、剩餘時間、力盡次數、蓄力段數、部位破壞提示
- **道具**：回復藥（回復 40）、回復藥G（回復 80）各 10 個；喝藥時只能慢走、被打中會中斷
- **打擊感**：命中火花 / 血花、打擊音（依蓄力段數加重）、弱點金屬聲、刀光、蓄力升段音、咆哮衝擊波
- **叢林地圖**：程式產生的地形、樹木、岩石、水池、光束與粒子

## 操作

| 動作 | 鍵盤 / 滑鼠 | 手把 |
|---|---|---|
| 移動 | WASD | 左搖桿 |
| 鏡頭 | 滑鼠 | 右搖桿 |
| 衝刺 | Shift | RT |
| 翻滾 | Space | A |
| 攻擊（按住蓄力） | 左鍵 | Y |
| 橫掃（蓄力中 = 鐵山靠） | 右鍵 | B |
| 拔刀 / 收刀 | E | X |
| 鎖定目標 / 鏡頭回正 | Q | LB |
| 使用道具（拔刀時自動收刀） | R | 十字鍵 ↑ |
| 切換道具 | Z / C、滑鼠滾輪 | 十字鍵 ← → |
| 釋放 / 鎖定游標 | Esc | — |
| 結算畫面重新開始 | Enter / Space | A |

**除錯鍵**：F1 慢動作 · F2 除錯面板 · F4 怪物重生 · F5 暫停怪物 AI

## 環境需求

- **Unity 6000.6.11f1**（Unity 6.6）
- Universal Render Pipeline（URP）
- Input System
- Windows（HUD 中文字使用系統內建的微軟正黑體）

## 開始使用

1. 用 Unity Hub 開啟本資料夾（第一次開啟會花幾分鐘建立 `Library`）。
2. 開啟場景 `Assets/Scenes/Jungle_Arena.unity`。
3. 按 Play。

### 編輯器選單（MH）

專案的設定步驟都做成選單，可以重複執行：

| 選單 | 用途 |
|---|---|
| **MH ▸ Rebuild Full Test Scene** | 在目前場景重建獵人、武器、戰鬥設定與怪物 |
| **MH ▸ Environment ▸ …** | 建立 / 重建叢林地圖 |
| **MH ▸ Animation ▸ 1–4** | 匯入 Mixamo 動畫、建立 Animator、換上角色模型（見 `MIXAMO_SETUP.md`） |
| **MH ▸ Monster ▸ Spawn Dragon** | 生成龍（自動設定動畫、受擊判定、攻擊判定） |
| **MH ▸ Monster ▸ Ground Monsters** | 修正怪物模型浮空 / 陷地 |
| **MH ▸ Hunt ▸ Setup Hunt In Current Scene** | 建立狩獵流程與 HUD（營地、逃跑區域、任務設定），並一併設定道具與打擊感 |
| **MH ▸ Feedback ▸ Setup Hit Feedback** | 只重建打擊感（命中特效、音效、刀光） |
| **MH ▸ Items ▸ Setup Items** | 只重建道具（回復藥、道具欄） |
| **MH ▸ Cleanup ▸ Remove Placeholder Primitives** | 移除原型期的方塊・圓球替身 |

## 專案結構

```
Assets/
├─ Scripts/
│  ├─ Camera/      第三人稱鏡頭、鎖定
│  ├─ Combat/      判定、傷害計算、頓幀
│  ├─ Core/        狀態機、角色本地時鐘、角色軟碰撞
│  ├─ Data/        ScriptableObject（招式、武器、怪物、任務）
│  ├─ Hunt/        狩獵流程、HUD
│  ├─ Input/       輸入讀取、輸入緩衝
│  ├─ Monster/     怪物 AI、動畫、部位
│  ├─ Player/      獵人狀態機、移動、耐力、動畫
│  ├─ Feedback/    命中特效、音效、刀光
│  ├─ Debug/       除錯面板、傷害數字
│  └─ Editor/      一鍵設定工具（MH 選單）
├─ Data/           招式 / 武器 / 怪物 / 任務的數值資產
├─ Scenes/         Jungle_Arena（正式場景）
├─ Art/            獵人模型與動畫、叢林素材
└─ FourEvilDragonsHP/  龍模型（Asset Store）
```

架構與設計決定的詳細說明見 **[ARCHITECTURE.md](ARCHITECTURE.md)**，每天的實作紀錄在文件最後。

## 調整數值

大部分數值都是 ScriptableObject，不用改程式：

- 招式（動作值、蓄力門檻、判定時間、霸體）：`Assets/Data/Weapons/Greatsword/`
- 獵人（移動、翻滾、耐力、受擊）：`Assets/Data/Player/`
- 怪物（血量、速度、招式、部位、憤怒）：`Assets/Data/Monsters/<怪物>/`
- 任務（時限、力盡次數、逃跑時機）：`Assets/Data/Quests/`
- 道具（回復量、使用時間、攜帶數）：`Assets/Data/Items/`

## 素材來源

- 獵人模型與動畫：[Mixamo](https://www.mixamo.com/)
- 龍：Unity Asset Store「Dragon for Boss Monster : HP」（付費素材，依 Asset Store 授權使用，請勿另外散布）
- 叢林地圖、大劍、音效：程式產生

## 接下來

- [x] 打擊感：命中特效、斬擊音效、咆哮特效（音效為程式合成的原型音效）
- [ ] 替換成正式音效素材
- [ ] 怪物逃跑改用 NavMesh 尋路
- [ ] 更多武器與魔物
