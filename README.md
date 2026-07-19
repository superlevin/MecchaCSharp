# 壽山躲喵喵 — MecchaEspCSharp

**MECCHA CHAMELEON**（Steam / UE5.6）的外部 Box/Dot ESP 工具，以 C# / WinForms 開發。**ESP-only**——不含自瞄，核心是一條開機啟動鏈（bootstrap chain）：特徵碼掃描找到引擎全域變數、動態解析屬性偏移量、再用透明疊加層畫出角色標記。

External dot ESP tool for **MECCHA CHAMELEON** (Steam / UE5.6), built in C# / WinForms. **ESP-only** — no aimbot. The core is a bootstrap chain that pattern-scans engine globals, dynamically resolves member offsets, and renders player markers through a transparent overlay.

**[繁體中文](#繁體中文)** | **[English](#english)**

---

## 繁體中文

### 這是什麼

一個完全**外部**的 ESP 工具，不對遊戲行程做 DLL 注入、不掛勾（hook）、不依賴 UE4SS。運作方式是：

1. 用特徵碼掃描找到遊戲主程式（`PenguinHotel-Win64-Shipping.exe`）裡的 `GUObjectArray` 全域變數位址；
2. 由此推算（或掃描備援）出 `FNamePool` 字串池位址；
3. 走訪 UObject 陣列、動態解析出每個要用到的欄位偏移量（`OffsetResolver` 沿著 `ChildProperties`／`SuperStruct` 往上找，不是寫死的數字）；
4. 用一個透明、滑鼠可穿透的 WinForms 疊加層（`OverlayForm`）畫在遊戲視窗上方，每秒約 60 次重新投影並繪製。

整套工具從頭到尾**只讀取**遊戲記憶體，沒有任何一行程式碼會寫入遊戲行程

### 特色

- 完全外部（無注入、無掛勾）
- 特徵碼掃描 `GUObjectArray`，走訪 UE 物件陣列
- 動態解析屬性偏移量，多數遊戲更新後仍可運作
- 圓點 ESP（依距離縮放）
- 連線（Snap Lines）、暱稱與距離標籤
- 可拖曳、永遠置頂的浮動設定選單，**Insert** 或 **F1** 切換顯示／隱藏
- 設定自動存檔（執行檔旁的 `config.ini`）
- 額外顯示本機玩家（自己）的標記，方便校正投影是否正確
- 除錯計數顯示（PlayerArray／關卡掃描的總筆數與有效筆數），用來分辨「真的沒人」跟「偏移量解析壞了」

### 系統需求

- Windows 10 / 11（x64）
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)（若只是要跑 `publish/` 底下已經建置好的單一執行檔則不需要）
- 遊戲以視窗化或無邊框視窗模式執行

### 建置與執行

```powershell
# 在 MecchaEspCSharp.csproj 所在目錄下
dotnet build -c Release

# 或直接執行（先啟動遊戲）
dotnet run -c Release
```

打包成單一執行檔（`publish/` 底下已有一份建置好的範例）：

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

### 使用方式

1. 啟動 MECCHA CHAMELEON。
2. 執行 `MecchaEspCSharp.exe`（或 `dotnet run`）。若開機啟動鏈中任何一步失敗（遊戲沒開、特徵碼掃描失敗、必要偏移量解析不出來），會跳出訊息框告知原因，而不會無聲無息地閃退。
3. 疊加層視窗會蓋在遊戲畫面上方，設定選單同時開啟。
4. 按 **Insert** 或 **F1** 顯示／隱藏設定選單。
5. 在選單裡調整各項開關、顏色、圓點大小等，會即時生效並自動存檔。

> ESP 讀取 `GameState -> PlayerArray` 取得其他玩家；需進入有其他玩家的對局／大廳才會看到敵方標記。勾選「顯示本機玩家」可以在沒有其他玩家時，先確認投影計算是否正常。

### 診斷模式

```powershell
MecchaEspCSharp.exe --diag-names
```

只跑名稱解析診斷（不開啟一般 GUI）：印出開機解析結果、`PlayerState`／`Pawn` 的完整屬性清單、目前場上每位玩家實際讀出來的暱稱，結果寫到執行檔旁的 `diag-names.log`（刻意寫成 UTF-8 檔案而非印到主控台，避免中日韓字元亂碼、也避免輸出被重導向時的例外）。用來排查「暱稱顯示不出來」這類問題非常好用。

### 設定檔

所有設定存在執行檔旁的 `config.ini`，格式是單純的 `[ESP]` 區段加「鍵=值」，第一次執行找不到檔案時會直接套用內建預設值，不會報錯。

### 已知限制 / 注意事項

- **遊戲視窗標題比對是精確字串**：`"Chameleon  "`（結尾有兩個空白字元），寫在 `OverlayForm.FindGameWindow()`。標題若被遊戲更新改掉，疊加層會找不到視窗、退回 1920×1080 的預設尺寸，畫面就會對不準，需要留意並更新程式碼。
- **一切都跟目前這個遊戲版本綁定**：`FnamePoolDelta`、兩組特徵碼、`OFFSETS` 裡的基礎偏移量都是針對目前 build 量測出來的，遊戲更新可能讓它們失效。動態解析器只保護「屬性欄位」層級的偏移量，不保護這幾個底層錨點。
- **只支援 Windows**：使用 `user32.dll`（`FindWindow`／`GetAsyncKeyState`／視窗樣式）與 WinForms 疊加層，無法跨平台。

### 免責聲明

本專案僅供**教育與研究用途**。在線上遊戲中使用外掛或未經授權的第三方工具，可能違反該遊戲的服務條款，並可能導致帳號停權或永久封禁。作者對於使用或誤用本軟體所造成的任何損害、封禁或其他後果概不負責，使用者需自行承擔風險。

---

## English

### What this is

A fully **external** ESP tool — no DLL injection, no hooking, no UE4SS dependency. It works by:

1. Pattern-scanning the game's main module (`PenguinHotel-Win64-Shipping.exe`) to locate the `GUObjectArray` global.
2. Deriving (or pattern-scanning as a fallback) the `FNamePool` string-pool address from it.
3. Walking the UObject array and dynamically resolving every field offset it needs (`OffsetResolver` walks `ChildProperties`/`SuperStruct` at runtime rather than relying on hardcoded numbers).
4. Rendering through a transparent, click-through WinForms overlay (`OverlayForm`) drawn over the game window at roughly 60 Hz.

The tool **only reads** game memory end to end — no code path writes to the game process, so there is no aimbot in this build (an aimbot would require writing `AController::ControlRotation`, which is intentionally not implemented here).

### Features

- Fully external (no injection, no hooks)
- Pattern-scans `GUObjectArray` and walks the UE object array
- Dynamically resolved member offsets — survives most game updates
- Dot ESP with distance scaling
- Snap lines, name & distance labels
- Draggable, always-on-top settings menu, toggled with **Insert** or **F1**
- Settings persisted automatically to `config.ini` next to the executable
- Optional local-player marker to verify the projection math without needing other players
- On-screen debug counters (PlayerArray / level-scan totals vs. valid entries) to distinguish "no players" from "offset resolution broke"

### Requirements

- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (not required if you just run the prebuilt single-file exe under `publish/`)
- Game running in windowed or borderless-windowed mode

### Build & run

```powershell
# from the MecchaEspCSharp.csproj directory
dotnet build -c Release

# or run directly (launch the game first)
dotnet run -c Release
```

To produce a single-file executable (a prebuilt sample already exists under `publish/`):

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

### Usage

1. Launch MECCHA CHAMELEON.
2. Run `MecchaEspCSharp.exe` (or `dotnet run`). If any step of the bootstrap chain fails (game not running, pattern scan failed, a required offset couldn't be resolved), a message box reports the reason instead of the app silently crashing.
3. A transparent overlay appears over the game window, and the settings menu opens alongside it.
4. Press **Insert** or **F1** to show/hide the settings menu.
5. Toggle features, colors, and dot size from the menu — changes apply immediately and are saved automatically.

> The ESP reads `GameState -> PlayerArray` for other players. Load into a match/lobby with other players for enemy markers to appear. Enable "Show Local Player" to verify the projection without needing enemies present.

### Diagnostic mode

```powershell
MecchaEspCSharp.exe --diag-names
```

Runs only the name-resolution diagnostic (no GUI): dumps the bootstrap resolution results, the full property lists for `PlayerState`/`Pawn`, and the actual decoded nickname for every player currently in `PlayerArray`. Output is written to `diag-names.log` next to the executable (deliberately a UTF-8 file rather than console output, to avoid mojibake on CJK names and exceptions when output is redirected). Useful for tracking down "nickname doesn't show" issues.

### Configuration

All settings live in `config.ini` next to the executable — a simple `[ESP]` section with `key=value` lines. If the file doesn't exist yet (first run), built-in defaults are used silently.

### Notes / known limitations

- **No aimbot in this build**: `MecchaEsp` only ever reads memory, by design.
- **The game window title match is an exact string**: `"Chameleon  "` (two trailing spaces), in `OverlayForm.FindGameWindow()`. If a game update changes the title, the overlay silently fails to find the window and falls back to a 1920×1080 default size — the overlay will be misaligned until the code is updated.
- **Everything is tied to the current game build**: `FnamePoolDelta`, both pattern signatures, and the base offsets in `OFFSETS` were measured against the current build. A game update can invalidate any of them. The dynamic resolver only protects member-offset lookups, not these lower-level anchors.
- **Windows-only** by construction: uses `user32.dll` (`FindWindow`/`GetAsyncKeyState`/window styles) and a WinForms overlay — no cross-platform support.

### Disclaimer

This project is provided for **educational and research purposes only**. Using cheats or unauthorized third-party tools in online games may violate the game's Terms of Service and can result in account suspension or permanent ban. The authors assume no liability for any damages, bans, or other consequences resulting from the use or misuse of this software. Use at your own risk.
