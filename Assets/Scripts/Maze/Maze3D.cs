using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine.InputSystem;

/// <summary>
/// 一人称視点迷路（ハブ迷路方式）
///
///  ・起動すると「ハブ迷路」を歩ける。
///  ・ハブ迷路の宝箱マスがコース入口。宝箱の番号 N = コース N。
///    宝箱マスの上で Space を押すとそのコースが始まる。
///  ・コースのゴールに着くとタイムが出て、「もう一度(R)」「ハブに戻る(C)」。
///    ハブに戻ると、入った宝箱の隣（来た方向の1マス後ろ）に宝箱を向いて立つ。
///    クリアしたコースの宝箱は緑になる。
///  ・コースをクリアすると、そのコースの unlock 能力がハブで使えるようになる。
///  ・ワープの星（mazemaker の W で置く 赤/青/緑）：乗ると同じ色のもう1つへ飛ぶ。
///    ハブの星は「ワープ」解放後（unlock=Warp のコースをクリア）だけ使える。
///  ・矢印の床（mazemaker の矢印ボタン）：そのマスからは矢印の向きにしか出られない。
///  ・スイッチと扉（黄/紫/水色）：スイッチを踏むと同じ色の扉が開閉。入るたびに全部閉に戻る。
///  ・回転スイッチ（オレンジの ↻、mazemaker の K）：踏むたびに全部の矢印が右に90°回る。入るたびに元の向き。
///    ※ 矢印・スイッチ・扉・回転は重力反転コースでは使わない。
///  ・マップ（M）を一度も開かずにクリアすると王冠（コースごとに1個まで）。
///  ・T：チートモード（デバッグ用）。全能力が使え、「行,列[,階]」+Enter で好きな場所へ。
///    入力中 Esc で閉じる、T でチート OFF。コース中にチート移動するとクリアは記録しない。
///    クリア・王冠は PlayerPrefs に保存（Edit > Clear All PlayerPrefs で消える）。
///
///  迷路データは mazemaker（MazeEditorStandalone）の MazeEditorSaveN.txt。
///  旧 MazeSaveN.txt（16×18 固定）も読み込めます。
///
///  ・R：一手戻る（前進・階の移動・重力反転を1つずつ取り消す。扉・矢印の向きも戻る）。
///    詰んだ（もうゴール／ハブでは宝箱に着けない）ときは「R で戻って」と出続ける。
///
///  W:前進  A:左  D:右  S:180°  R:一手戻る  M:マップ  Space:コース開始
/// </summary>

// コースをクリアするとハブで使えるようになる能力
public enum HubAbility { None, Elevator, Gravity, WallBreak, Warp, Rotate }

// ハブの宝箱の上に出す目印（Auto = unlock の能力から決める）
public enum CourseIcon { Auto, Warp, Gravity, WallBreak, Elevator, Rotate, None }

[System.Serializable]
public class MazeCourse
{
    public string courseName = "コース";

    [Tooltip("このコースをクリアするとハブで使えるようになる能力")]
    public HubAbility unlock = HubAbility.None;

    [Tooltip("ハブの宝箱の上に出す目印（Auto なら unlock から：ワープ=星 重力=上下矢印 壁破壊=ハンマー エレベーター）")]
    public CourseIcon icon = CourseIcon.Auto;

    [Tooltip("Assets 直下のファイル名（例: MazeEditorSave11.txt）")]
    public string mazeFile = "";

    [Tooltip("2階建て／重力反転コースの2つ目の迷路（空なら1枚だけ）")]
    public string mazeFile2 = "";

    [Header("重力反転コース")]
    [Tooltip("ON にすると mazeFile=下側・mazeFile2=上側 の重力反転コースになる（Space で反転）")]
    public bool gravityFlip = false;

    [Header("スタート（0 ならファイルの S: を使う）")]
    public int startRow = 0, startCol = 0;
    [Tooltip("0=北 1=東 2=南 3=西")]
    public int startFacing = 2;

    [Header("ゴール（2階建てのとき、何階のゴールか）")]
    public int goalFloor = 1;

    [Tooltip("フロア間接続点（赤ブロック）。2階建てで空なら既定の6か所")]
    public List<Vector2Int> portals = new List<Vector2Int>();
}

public class Maze3D : MonoBehaviour
{
    [Header("ハブ迷路（コース選択用）")]
    [Tooltip("Assets 直下のファイル名。宝箱マスがコース入口になります")]
    public string hubFile = "MazeEditorSave3.txt";

    [Header("コース一覧（上から 宝箱1, 宝箱2, … に対応）")]
    public List<MazeCourse> courses = new List<MazeCourse>();

    [Header("サイズ")]
    public float cellSize   = 4f;
    public float wallHeight = 3f;

    // ════════════════════════════════════════════════════
    //  迷路データ
    // ════════════════════════════════════════════════════
    public class MazeData
    {
        public int rows = 16, cols = 18;
        public bool[,] H;   // [rows, cols-1] 縦壁
        public bool[,] V;   // [rows-1, cols] 横壁
        public List<Vector2Int> treasures = new List<Vector2Int>();
        public Vector2Int start = new Vector2Int(1, 1);
        public Vector2Int goal  = new Vector2Int(16, 18);
        public int startFacing  = 2;
        // ワープの星（0=赤 1=青 2=緑）。mazemaker の WR:/WB:/WG: 行
        public List<Vector2Int>[] warps = {
            new List<Vector2Int>(), new List<Vector2Int>(), new List<Vector2Int>()
        };
        // 矢印の床（値=向き 0=北 1=東 2=南 3=西）、スイッチ・扉（値=色 0=黄 1=紫 2=水色）
        public Dictionary<Vector2Int, int> arrows   = new Dictionary<Vector2Int, int>();
        public Dictionary<Vector2Int, int> switches = new Dictionary<Vector2Int, int>();
        public Dictionary<Vector2Int, int> doors    = new Dictionary<Vector2Int, int>();
        // 回転スイッチ（RT: 行,列,0）。踏むと全部の矢印が右に90°回る
        public Dictionary<Vector2Int, int> rotators = new Dictionary<Vector2Int, int>();
    }

    // 回転スイッチで矢印が右に何回回ったか（コース/ハブに入るたびに 0）
    int arrowRot = 0;
    int hubArrowRot = 0;   // コース中に覚えておくハブの矢印の回転
    List<KeyValuePair<GameObject, int>> arrowObjs = new List<KeyValuePair<GameObject, int>>();   // 矢印と元の向き
    int ArrowDir(int baseDir) => (baseDir + arrowRot) % 4;
    static readonly Color RotateCol = new Color(1f, 0.45f, 0.1f);

    static readonly string[] SwitchName = { "黄", "紫", "水色" };
    static readonly Color[]  SwitchCol  = {
        new Color(1f, 0.85f, 0.1f), new Color(0.65f, 0.3f, 0.9f), new Color(0.2f, 0.85f, 0.95f)
    };
    bool[] doorOpen = new bool[3];   // 色ごとの扉の開閉（コース/ハブに入るたびに全部閉）
    List<KeyValuePair<GameObject, int>> doorBoxes = new List<KeyValuePair<GameObject, int>>();

    static readonly string[] WarpKey  = { "WR", "WB", "WG" };
    static readonly string[] WarpName = { "赤", "青", "緑" };
    static readonly Color[]  WarpCol  = {
        new Color(0.95f, 0.15f, 0.15f), new Color(0.2f, 0.45f, 1f), new Color(0.1f, 0.75f, 0.2f)
    };

    static int WarpColorAt(MazeData d, Vector2Int p)
    {
        for (int i = 0; i < d.warps.Length; i++) if (d.warps[i].Contains(p)) return i;
        return -1;
    }

    MazeData   hub;              // ハブ迷路
    MazeData[] floors;           // 今いる迷路（1階建てなら要素1）
    int        floorIdx = 0;     // 0 始まり
    MazeData   cur => floors[floorIdx];
    List<Vector2Int> activePortals = new List<Vector2Int>();
    int        goalFloor = 1;
    bool       gravityCourse = false;   // true のとき floorIdx 0=下側 / 1=上側
    bool       inHub = true;
    int        currentCourse = -1;

    // ハブに戻るときの位置（入った宝箱と、そのときの向き）
    Vector2Int hubChest = new Vector2Int(-1, -1);
    int        hubEnterFacing = 2;
    HashSet<int> clearedCourses = new HashSet<int>();

    // 王冠：マップ（M）を一度も開かずにクリアすると、コースごとに1個
    HashSet<int> crowns = new HashSet<int>();
    bool   mapUsed = false;    // 今回のプレイでマップを開いたか
    string clearExtra = "";    // クリア画面に足す一言（王冠・能力解放）

    // チートモード（デバッグ用）：T で ON。全能力が使え、座標を入れて好きな場所へ飛べる
    bool   cheatMode  = false;
    bool   cheatInput = false;   // 座標入力中（移動キーは止まる）
    string cheatBuf   = "";
    bool   cheatUsedThisRun = false;   // コース中にチート移動した → クリアしても記録しない
    GameObject          cheatPanel;
    UnityEngine.UI.Text cheatText;

    // ハブで使える能力（解放済みのコースの unlock）。チート中は全部（あとで足す壁破壊も含む）
    public bool HasAbility(HubAbility a)
    {
        if (cheatMode) return true;
        foreach (int i in clearedCourses)
            if (i >= 0 && i < courses.Count && courses[i].unlock == a) return true;
        return false;
    }

    static string AbilityName(HubAbility a) => a switch {
        HubAbility.Elevator  => "エレベーター",
        HubAbility.Gravity   => "重力反転",
        HubAbility.WallBreak => "壁破壊",
        HubAbility.Warp      => "ワープ",
        HubAbility.Rotate    => "回転スイッチ",
        _                    => ""
    };

    // 進み具合の保存（PlayerPrefs。消すときは Edit > Clear All PlayerPrefs）
    void LoadProgress()
    {
        clearedCourses.Clear(); crowns.Clear();
        for (int i = 0; i < courses.Count; i++)
        {
            if (PlayerPrefs.GetInt($"Maze3D_clear_{i}", 0) == 1) clearedCourses.Add(i);
            if (PlayerPrefs.GetInt($"Maze3D_crown_{i}", 0) == 1) crowns.Add(i);
        }
    }

    void SaveProgress()
    {
        foreach (int i in clearedCourses) PlayerPrefs.SetInt($"Maze3D_clear_{i}", 1);
        foreach (int i in crowns)         PlayerPrefs.SetInt($"Maze3D_crown_{i}", 1);
        PlayerPrefs.Save();
    }

    // 2階建てコースの既定の接続点
    static readonly Vector2Int[] DefaultPortals = {
        new Vector2Int(6,  17), new Vector2Int(13, 13), new Vector2Int(10, 16),
        new Vector2Int(11, 18), new Vector2Int(14, 6),  new Vector2Int(16, 15),
    };

    // プレイヤー状態
    int playerRow = 1, playerCol = 1;
    int facing    = 2;      // 0=北(-Z) 1=東(+X) 2=南(+Z) 3=西(-X)
    bool isMoving = false;
    bool cleared  = false;
    float startTime = 0f;

    static readonly int[]   DR = { -1, 0, 1,  0 };
    static readonly int[]   DC = {  0, 1, 0, -1 };
    static readonly float[] FaceAngle = { 0f, 90f, 180f, 270f };

    // 描画
    List<GameObject> mazeObjects = new List<GameObject>();
    List<Transform>  courseLabels = new List<Transform>();
    Transform playerTf;
    Camera    firstPersonCam;
    GameObject camRoot;

    // UI
    GameObject uiRoot;
    GameObject mapOverlay;
    GameObject clearOverlay;
    UnityEngine.UI.Text infoText;
    UnityEngine.UI.Text titleText;
    UnityEngine.UI.Text noticeText;
    Font builtinFont;

    // ════════════════════════════════════════════════════
    void Start()
    {
        builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (courses == null) courses = new List<MazeCourse>();
        if (courses.Count == 0)
        {
            // 最初に作った3D迷路（MazeSave2=1階 / MazeSave3=2階）をコース1に
            courses.Add(new MazeCourse {
                courseName = "迷路1",
                mazeFile   = "MazeSave2.txt",
                mazeFile2  = "MazeSave3.txt",
                startRow = 16, startCol = 1, startFacing = 2,
                goalFloor = 2,
                unlock    = HubAbility.Elevator
            });
            // 重力反転コース（下=保存4 / 上=保存5、スタートもゴールも保存4のもの）
            courses.Add(new MazeCourse {
                courseName  = "重力迷路",
                mazeFile    = "MazeEditorSave4.txt",
                mazeFile2   = "MazeEditorSave5.txt",
                gravityFlip = true,
                goalFloor   = 1,
                unlock      = HubAbility.Gravity
            });
            // ワープ迷路（mazemaker 保存8。赤・青・緑の星で区画を渡る）
            courses.Add(new MazeCourse {
                courseName = "ワープ迷路",
                mazeFile   = "MazeEditorSave8.txt",
                unlock     = HubAbility.Warp
            });
            // 回転迷路（mazemaker 保存7。5×5、矢印と回転スイッチだけ）
            courses.Add(new MazeCourse {
                courseName = "回転迷路",
                mazeFile   = "MazeEditorSave7.txt",
                unlock     = HubAbility.Rotate
            });
        }

        LoadProgress();
        hub = LoadMaze(hubFile) ?? MakeEmpty(16, 18);
        SetupCamera();
        SetupUI();
        EnterHub();
        if (Keyboard.current != null) Keyboard.current.onTextInput += OnCheatChar;
    }

    void OnDestroy()
    {
        if (Keyboard.current != null) Keyboard.current.onTextInput -= OnCheatChar;
    }

    // ════════════════════════════════════════════════════
    //  迷路の読み込み（MazeEditorSave / 旧 MazeSave 両対応）
    // ════════════════════════════════════════════════════
    public MazeData LoadMaze(string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        string path = Path.Combine(Application.dataPath, fileName);
        if (!File.Exists(path)) { Debug.LogWarning($"[Maze3D] {fileName} が見つかりません"); return null; }

        string[] lines = File.ReadAllLines(path);

        // サイズ（// … rows=18 cols=18 / // SIZE r c）
        int nr = 0, nc = 0;
        foreach (var line in lines)
        {
            if (!line.StartsWith("//")) continue;
            foreach (var tok in line.Split(' '))
            {
                if (tok.StartsWith("rows=")) int.TryParse(tok.Substring(5), out nr);
                if (tok.StartsWith("cols=")) int.TryParse(tok.Substring(5), out nc);
            }
            if (line.StartsWith("// SIZE"))
            {
                var ps = line.Substring(7).Trim().Split(' ');
                if (ps.Length >= 2) { int.TryParse(ps[0], out nr); int.TryParse(ps[1], out nc); }
            }
        }
        if (nr <= 0 || nc <= 0)   // 旧形式は 16×18 固定
        {
            int hLines = 0, width = 0; bool rh = false;
            foreach (var line in lines)
            {
                if (line.StartsWith("H:")) { rh = true;  continue; }
                if (line.StartsWith("V:")) { rh = false; continue; }
                if (line.StartsWith("//") || line.Length == 0) continue;
                if (rh) { hLines++; width = Mathf.Max(width, line.TrimEnd().Length); }
            }
            nr = hLines  > 0 ? hLines    : 16;
            nc = width   > 0 ? width + 1 : 18;
        }
        nr = Mathf.Clamp(nr, 3, 60); nc = Mathf.Clamp(nc, 3, 60);

        var d = MakeEmpty(nr, nc);
        d.goal = new Vector2Int(nr, nc);

        bool readH = false, readV = false, readT = false;
        int ih = 0, iv = 0;
        foreach (var line in lines)
        {
            // 矢印・スイッチ・扉（AR:/SW:/DR: 行,列,値 …）
            var cellDict = line.StartsWith("AR:") ? d.arrows
                         : line.StartsWith("SW:") ? d.switches
                         : line.StartsWith("DR:") ? d.doors
                         : line.StartsWith("RT:") ? d.rotators : null;
            if (cellDict != null)
            {
                readH = readV = readT = false;
                int maxV = cellDict == d.arrows ? 3 : cellDict == d.rotators ? 0 : 2;
                foreach (var tok in line.Substring(3).Trim().Split(' '))
                {
                    var ps = tok.Split(',');
                    if (ps.Length == 3 && int.TryParse(ps[0], out int ar) && int.TryParse(ps[1], out int ac)
                        && int.TryParse(ps[2], out int av) && ar >= 1 && ar <= nr && ac >= 1 && ac <= nc)
                        cellDict[new Vector2Int(ar, ac)] = Mathf.Clamp(av, 0, maxV);
                }
                continue;
            }

            int wk = System.Array.FindIndex(WarpKey, k => line.StartsWith(k + ":"));
            if (wk >= 0)
            {
                readH = readV = readT = false;
                foreach (var tok in line.Substring(3).Trim().Split(' '))
                {
                    var ps = tok.Split(',');
                    if (ps.Length == 2 && int.TryParse(ps[0], out int wr) && int.TryParse(ps[1], out int wc)
                        && wr >= 1 && wr <= nr && wc >= 1 && wc <= nc && d.warps[wk].Count < 2)
                        d.warps[wk].Add(new Vector2Int(wr, wc));
                }
                continue;
            }
            if (line.StartsWith("H:")) { readH = true;  readV = false; readT = false; continue; }
            if (line.StartsWith("V:")) { readH = false; readV = true;  readT = false; continue; }
            if (line.StartsWith("T:")) { readH = false; readV = false; readT = true;  continue; }
            if (line.StartsWith("//")) continue;

            if (line.StartsWith("S:") || line.StartsWith("G:"))
            {
                readH = readV = readT = false;
                var ps = line.Substring(2).Split(',');
                if (ps.Length == 2 && int.TryParse(ps[0], out int a) && int.TryParse(ps[1], out int b))
                {
                    var v = new Vector2Int(Mathf.Clamp(a, 1, nr), Mathf.Clamp(b, 1, nc));
                    if (line[0] == 'S') d.start = v; else d.goal = v;
                }
                continue;
            }

            if (readH && ih < nr)
            {
                for (int c = 0; c < Mathf.Min(line.Length, nc - 1); c++) d.H[ih, c] = line[c] == '1';
                ih++;
            }
            else if (readV && iv < nr - 1)
            {
                for (int c = 0; c < Mathf.Min(line.Length, nc); c++) d.V[iv, c] = line[c] == '1';
                iv++;
            }
            else if (readT)
            {
                var ps = line.Split(',');
                if (ps.Length == 2 && int.TryParse(ps[0], out int tr) && int.TryParse(ps[1], out int tc))
                {
                    var v = new Vector2Int(Mathf.Clamp(tr, 1, nr), Mathf.Clamp(tc, 1, nc));
                    if (!d.treasures.Contains(v)) d.treasures.Add(v);
                }
            }
        }
        return d;
    }

    MazeData MakeEmpty(int nr, int nc)
    {
        return new MazeData {
            rows = nr, cols = nc,
            H = new bool[nr, Mathf.Max(nc - 1, 1)],
            V = new bool[Mathf.Max(nr - 1, 1), nc],
            start = new Vector2Int(1, 1),
            goal  = new Vector2Int(nr, nc)
        };
    }

    // ════════════════════════════════════════════════════
    //  ハブ / コースの開始
    // ════════════════════════════════════════════════════
    void EnterHub()
    {
        CloseOverlays();
        inHub = true; currentCourse = -1;
        floors = new[] { hub };
        floorIdx = 0; goalFloor = 1; gravityCourse = false;
        for (int i = 0; i < doorOpen.Length; i++) doorOpen[i] = false;
        arrowRot = hubArrowRot;   // ハブの矢印はコースに行って戻っても向きそのまま
        ClearHistory(); stuck = false;
        activePortals.Clear();

        bool returned = hubChest.x > 0 && PlaceNextToChest();
        if (!returned) PlaceAtStart();

        BuildMaze();
        UpdateTitle();
        UpdateInfo();
        ShowNotice(returned
            ? $"ハブに戻りました（クリア {clearedCourses.Count}/{courses.Count}  王冠 {crowns.Count}/{courses.Count}）"
            : "宝箱の上で Space を押すとコースが始まります");
    }

    // 入った宝箱の隣に、宝箱の方を向いて立つ（来た方向の1マス後ろを優先）
    bool PlaceNextToChest()
    {
        int back = (hubEnterFacing + 2) % 4;
        int[] order = { 0, 1, 3, 2 };   // 後ろ → 左右 → 前
        foreach (int k in order)
        {
            int d = (back + k) % 4;
            if (HasWall(hubChest.x, hubChest.y, d)) continue;
            var n = new Vector2Int(hubChest.x + DR[d], hubChest.y + DC[d]);
            if (cur.treasures.Contains(n)) continue;   // 別の宝箱の上には立たない

            playerRow = n.x; playerCol = n.y;
            facing    = (d + 2) % 4;
            cleared = false; isMoving = false;
            if (playerTf != null) UpdatePlayerTransform();
            return true;
        }
        return false;
    }

    public void StartCourse(int index)
    {
        if (index < 0 || index >= courses.Count)
        { ShowNotice($"コース{index + 1} はまだ用意されていません"); return; }

        var co = courses[index];
        var f1 = LoadMaze(co.mazeFile);
        if (f1 == null)
        { ShowNotice($"{co.mazeFile} が読み込めません"); return; }

        var f2 = string.IsNullOrEmpty(co.mazeFile2) ? null : LoadMaze(co.mazeFile2);

        CloseOverlays();
        if (inHub) hubArrowRot = arrowRot;   // ハブの矢印の向きを覚えておく
        inHub = false; currentCourse = index;
        floors   = f2 != null ? new[] { f1, f2 } : new[] { f1 };
        floorIdx = 0;
        for (int i = 0; i < doorOpen.Length; i++) doorOpen[i] = false;
        arrowRot = 0;   // コースの矢印は入るたびに最初の向き
        ClearHistory(); stuck = false;
        gravityCourse = co.gravityFlip && f2 != null;
        goalFloor = gravityCourse ? 1
                  : f2 != null ? Mathf.Clamp(co.goalFloor, 1, 2) : 1;

        activePortals.Clear();
        if (f2 != null && !gravityCourse)
        {
            if (co.portals != null && co.portals.Count > 0) activePortals.AddRange(co.portals);
            else activePortals.AddRange(DefaultPortals);
        }

        // コース側でスタートを指定していればそれを使う
        if (co.startRow > 0 && co.startCol > 0)
            f1.start = new Vector2Int(co.startRow, co.startCol);
        f1.startFacing = Mathf.Clamp(co.startFacing, 0, 3);

        PlaceAtStart();
        BuildMaze();
        UpdateTitle();
        UpdateInfo();
        startTime = Time.time;
        mapUsed   = false;
        cheatUsedThisRun = false;
        ShowNotice(crowns.Contains(index) ? "王冠：獲得済み"
                                          : "マップを見ずにゴールすると王冠！");
    }

    void PlaceAtStart()
    {
        playerRow = Mathf.Clamp(cur.start.x, 1, cur.rows);
        playerCol = Mathf.Clamp(cur.start.y, 1, cur.cols);
        facing    = Mathf.Clamp(cur.startFacing, 0, 3);
        cleared = false; isMoving = false;
        if (playerTf != null) UpdatePlayerTransform();
    }

    void CloseOverlays()
    {
        if (mapOverlay   != null) { Destroy(mapOverlay);   mapOverlay   = null; }
        if (clearOverlay != null) { Destroy(clearOverlay); clearOverlay = null; }
    }

    // ════════════════════════════════════════════════════
    //  カメラ（一人称）
    // ════════════════════════════════════════════════════
    void SetupCamera()
    {
        var camGo = new GameObject("FPCamera");
        camGo.transform.SetParent(transform);
        camRoot = camGo;
        firstPersonCam = camGo.AddComponent<Camera>();
        firstPersonCam.fieldOfView     = 70f;
        firstPersonCam.nearClipPlane   = 0.1f;
        firstPersonCam.clearFlags      = CameraClearFlags.SolidColor;
        firstPersonCam.backgroundColor = new Color(0.5f, 0.5f, 0.5f);

        playerTf = camGo.transform;

        if (Camera.main != null && Camera.main != firstPersonCam)
            Camera.main.gameObject.SetActive(false);
    }

    // 今いる側の目線の高さ
    float EyeY => gravityCourse ? (floorIdx == 0 ? wallHeight * 0.25f : wallHeight * 0.75f)
                                : wallHeight * 0.5f;

    // 上側（重力反転中）は視界も上下が逆になる
    float RollAngle => (gravityCourse && floorIdx == 1) ? 180f : 0f;

    Vector3 CellWorldPos(int r, int c)
        => new Vector3((c - 0.5f) * cellSize, EyeY, -(r - 0.5f) * cellSize);

    void UpdatePlayerTransform()
    {
        playerTf.position = CellWorldPos(playerRow, playerCol);
        playerTf.rotation = Quaternion.Euler(0f, FaceAngle[facing], RollAngle);
    }

    // ════════════════════════════════════════════════════
    //  迷路構築（3D）
    // ════════════════════════════════════════════════════
    void BuildMaze()
    {
        foreach (var go in mazeObjects) if (go) Destroy(go);
        mazeObjects.Clear();
        courseLabels.Clear();
        doorBoxes.Clear();
        arrowObjs.Clear();

        if (gravityCourse) { BuildGravityMaze(); return; }

        int rows = cur.rows, cols = cur.cols;
        float cs = cellSize, wh = wallHeight;

        for (int r = 1; r <= rows; r++)
        for (int c = 1; c <= cols; c++)
        {
            float x = (c - 0.5f) * cs;
            float z = -(r - 0.5f) * cs;

            int ti = cur.treasures.IndexOf(new Vector2Int(r, c));
            bool isGoal = !inHub && floorIdx + 1 == goalFloor && r == cur.goal.x && c == cur.goal.y;

            var cell = new Vector2Int(r, c);
            int wcol = WarpColorAt(cur, cell);
            bool hasDoor = cur.doors.TryGetValue(cell, out int dcol);
            Color floorCol = isGoal      ? Color.yellow
                           : ti >= 0     ? new Color(1f, 0.82f, 0.1f)
                           : wcol >= 0   ? Color.Lerp(Color.white, WarpCol[wcol], 0.45f)
                           : hasDoor     ? Color.Lerp(Color.white, SwitchCol[dcol], 0.3f)
                                         : Color.white;
            mazeObjects.Add(MakeFlat(new Vector3(x, 0f, z), cs, cs, floorCol));
            mazeObjects.Add(MakeFlat(new Vector3(x, wh, z), cs, cs, new Color(0.8f, 0.8f, 0.8f)));

            // コース：フロア間接続点（ハブの目印と同じエレベーター。プレイヤー側を向く）
            if (!inHub && activePortals.Contains(new Vector2Int(r, c)))
            {
                var elev = MakeCourseIcon(new Vector3(x, wh * 0.4f, z), CourseIcon.Elevator);
                elev.transform.localScale = Vector3.one * (wh * 0.75f / 1.1f);   // 目印の高さ 1.1 → 壁の 3/4
                mazeObjects.Add(elev);
                courseLabels.Add(elev.transform);
            }

            // ワープの星（色つきの浮かぶ結晶。ハブではワープ未解放なら暗く）
            if (wcol >= 0)
            {
                bool usable = !inHub || HasAbility(HubAbility.Warp);
                var gem = MakeBox(new Vector3(x, wh * 0.18f, z),
                                  new Vector3(cs * 0.22f, cs * 0.22f, cs * 0.22f),
                                  usable ? WarpCol[wcol] : Color.Lerp(WarpCol[wcol], Color.gray, 0.7f));
                gem.transform.rotation = Quaternion.Euler(45f, 0f, 45f);
                mazeObjects.Add(gem);
            }

            // 矢印の床（床に描いた矢印。この向きにしか出られない）
            if (cur.arrows.TryGetValue(cell, out int adir))
            {
                var arrow = MakeFloorArrow(new Vector3(x, 0.02f, z), ArrowDir(adir), new Color(0.2f, 0.2f, 0.2f));
                mazeObjects.Add(arrow);
                arrowObjs.Add(new KeyValuePair<GameObject, int>(arrow, adir));
            }

            // 回転スイッチ（床のオレンジの ↻。踏むと矢印が全部右に90°回る）
            if (cur.rotators.ContainsKey(cell))
            {
                bool usable = !inHub || HasAbility(HubAbility.Rotate);   // ハブでは解放前は暗い
                mazeObjects.Add(MakeRotateMark(new Vector3(x, 0.03f, z),
                                usable ? RotateCol : Color.Lerp(RotateCol, Color.gray, 0.7f)));
            }

            // スイッチ（床の色つきの板）
            if (cur.switches.TryGetValue(cell, out int scol))
                mazeObjects.Add(MakeBox(new Vector3(x, 0.04f, z),
                                        new Vector3(cs * 0.45f, 0.08f, cs * 0.45f), SwitchCol[scol]));

            // 扉（閉まっているときはマスをふさぐ色つきの壁。開くと消える）
            if (hasDoor)
            {
                var box = MakeBox(new Vector3(x, wh * 0.5f, z),
                                  new Vector3(cs * 0.96f, wh, cs * 0.96f), SwitchCol[dcol] * 0.85f);
                box.SetActive(!doorOpen[dcol]);
                mazeObjects.Add(box);
                doorBoxes.Add(new KeyValuePair<GameObject, int>(box, dcol));
            }

            // ハブ：宝箱＝コース入口（台座＋コースの種類が分かる立体の目印。プレイヤー側を向く）
            if (inHub && ti >= 0)
            {
                bool done = clearedCourses.Contains(ti);
                bool crown = crowns.Contains(ti);   // 王冠があるときは文字の上に王冠を置くので、目印と文字を下げる
                mazeObjects.Add(MakeBox(new Vector3(x, 0.15f, z),
                                        new Vector3(cs * 0.45f, 0.3f, cs * 0.45f),
                                        done ? new Color(0.3f, 0.8f, 0.35f) : new Color(1f, 0.75f, 0.05f)));
                var kind = ti < courses.Count ? IconOf(courses[ti]) : CourseIcon.None;
                if (kind != CourseIcon.None)
                {
                    var icon = MakeCourseIcon(new Vector3(x, wh * (crown ? 0.3f : 0.46f), z), kind);
                    mazeObjects.Add(icon);
                    courseLabels.Add(icon.transform);
                }
                var label = MakeLabel(new Vector3(x, wh * (crown ? 0.6f : 0.82f), z),
                                      ti >= courses.Count ? $"{ti + 1} 準備中"
                                      : done ? $"{ti + 1}  クリア" : $"{ti + 1}");
                if (crown) MakeCrown(label.transform);
                mazeObjects.Add(label);
                courseLabels.Add(label.transform);
            }
        }

        // 縦壁（H）
        for (int r = 1; r <= rows; r++)
        for (int c = 1; c <= cols - 1; c++)
        {
            if (!cur.H[r - 1, c - 1]) continue;
            mazeObjects.Add(MakeBox(new Vector3(c * cs, wh * 0.5f, -(r - 0.5f) * cs),
                                    new Vector3(0.2f, wh, cs), Color.black));
        }
        // 横壁（V）
        for (int r = 1; r <= rows - 1; r++)
        for (int c = 1; c <= cols; c++)
        {
            if (!cur.V[r - 1, c - 1]) continue;
            mazeObjects.Add(MakeBox(new Vector3((c - 0.5f) * cs, wh * 0.5f, -r * cs),
                                    new Vector3(cs, wh, 0.2f), Color.black));
        }

        // 外壁
        float tw = cols * cs, th = rows * cs;
        mazeObjects.Add(MakeBox(new Vector3(tw * 0.5f, wh * 0.5f, 0.1f),        new Vector3(tw, wh, 0.2f), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(tw * 0.5f, wh * 0.5f, -(th + 0.1f)), new Vector3(tw, wh, 0.2f), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(-0.1f,     wh * 0.5f, -th * 0.5f),   new Vector3(0.2f, wh, th), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(tw + 0.1f, wh * 0.5f, -th * 0.5f),   new Vector3(0.2f, wh, th), Color.black));
    }

    // 重力反転コース：下側(floors[0])と上側(floors[1])を同じ空間に描く
    void BuildGravityMaze()
    {
        var lo = floors[0];
        var up = floors[1];
        int rows = Mathf.Max(lo.rows, up.rows);
        int cols = Mathf.Max(lo.cols, up.cols);
        float cs = cellSize, wh = wallHeight;
        float half = wh * 0.5f;

        // 床（下側）・天井（上側）
        for (int r = 1; r <= rows; r++)
        for (int c = 1; c <= cols; c++)
        {
            float x = (c - 0.5f) * cs;
            float z = -(r - 0.5f) * cs;

            bool goalLo = r == lo.goal.x && c == lo.goal.y;
            mazeObjects.Add(MakeFlat(new Vector3(x, 0f, z), cs, cs,
                                     goalLo ? Color.yellow : Color.white));
            mazeObjects.Add(MakeFlat(new Vector3(x, wh, z), cs, cs,
                                     new Color(0.72f, 0.78f, 0.9f)));
        }

        // 下側の壁（0 〜 高さの半分）／上側の壁（半分 〜 天井）
        BuildHalfWalls(lo, 0f,    half, Color.black);
        BuildHalfWalls(up, half,  half, new Color(0.15f, 0.25f, 0.55f));

        // 外壁（全高）
        float tw = cols * cs, th = rows * cs;
        mazeObjects.Add(MakeBox(new Vector3(tw * 0.5f, wh * 0.5f, 0.1f),         new Vector3(tw, wh, 0.2f), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(tw * 0.5f, wh * 0.5f, -(th + 0.1f)), new Vector3(tw, wh, 0.2f), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(-0.1f,     wh * 0.5f, -th * 0.5f),   new Vector3(0.2f, wh, th), Color.black));
        mazeObjects.Add(MakeBox(new Vector3(tw + 0.1f, wh * 0.5f, -th * 0.5f),   new Vector3(0.2f, wh, th), Color.black));
    }

    // 1枚の迷路の壁を、y = baseY から高さ h の範囲に描く
    void BuildHalfWalls(MazeData d, float baseY, float h, Color col)
    {
        float cs = cellSize;
        float cy = baseY + h * 0.5f;

        for (int r = 1; r <= d.rows; r++)
        for (int c = 1; c <= d.cols - 1; c++)
        {
            if (!d.H[r - 1, c - 1]) continue;
            mazeObjects.Add(MakeBox(new Vector3(c * cs, cy, -(r - 0.5f) * cs),
                                    new Vector3(0.2f, h, cs), col));
        }
        for (int r = 1; r <= d.rows - 1; r++)
        for (int c = 1; c <= d.cols; c++)
        {
            if (!d.V[r - 1, c - 1]) continue;
            mazeObjects.Add(MakeBox(new Vector3((c - 0.5f) * cs, cy, -r * cs),
                                    new Vector3(cs, h, 0.2f), col));
        }
    }

    // ════════════════════════════════════════════════════
    //  Update
    // ════════════════════════════════════════════════════
    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // クリア後：R でもう一度 / C でハブへ
        if (cleared)
        {
            if      (kb.rKey.wasPressedThisFrame) StartCourse(currentCourse);
            else if (kb.cKey.wasPressedThisFrame) EnterHub();
            return;
        }

        // チートモード：座標入力中はここで全部受ける
        if (cheatInput) { HandleCheatInput(kb); return; }
        if (kb.tKey.wasPressedThisFrame && !isMoving && mapOverlay == null) { OpenCheat(); return; }

        if (kb.mKey.wasPressedThisFrame) { ToggleMap(); return; }
        if (isMoving || mapOverlay != null) return;

        if      (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame)    TryMove();
        else if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame)  StartCoroutine(TurnAnim(TurnSign * -1));
        else if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) StartCoroutine(TurnAnim(TurnSign * +1));
        else if (kb.sKey.wasPressedThisFrame)                                         StartCoroutine(TurnAnim(2));
        else if (kb.spaceKey.wasPressedThisFrame)                                     TryEnterCourse();
        else if (kb.escapeKey.wasPressedThisFrame && !inHub)                          EnterHub();
        else if (kb.rKey.wasPressedThisFrame)                                         UndoStep();
    }

    int TurnSign => (gravityCourse && floorIdx == 1) ? -1 : 1;

    // ════════════════════════════════════════════════════
    //  チートモード（デバッグ用）
    // ════════════════════════════════════════════════════
    void OpenCheat()
    {
        if (!cheatMode)
        {
            cheatMode = true;
            BuildMaze();   // ハブの星などの見た目を「使える」に更新
        }
        cheatInput = true;
        cheatBuf   = "";
        RefreshCheatUI();
    }

    void CloseCheatInput() { cheatInput = false; RefreshCheatUI(); }

    void HandleCheatInput(Keyboard kb)
    {
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) CheatTeleport(cheatBuf);
        else if (kb.escapeKey.wasPressedThisFrame) CloseCheatInput();
        else if (kb.backspaceKey.wasPressedThisFrame && cheatBuf.Length > 0)
        { cheatBuf = cheatBuf.Substring(0, cheatBuf.Length - 1); RefreshCheatUI(); }
        else if (kb.tKey.wasPressedThisFrame)
        {
            cheatMode = false; cheatInput = false;
            BuildMaze(); RefreshCheatUI();
            ShowNotice("チートモード OFF");
        }
    }

    // 入力された文字（数字・カンマ・スペースだけ受け付ける）
    void OnCheatChar(char ch)
    {
        if (!cheatInput || cheatBuf.Length >= 12) return;
        // 日本語入力のままでも打てるように、全角の数字・空白・読点も半角にそろえる
        if (ch >= '０' && ch <= '９') ch = (char)('0' + (ch - '０'));
        if (ch == '　' || ch == '，' || ch == '、' || ch == '.' || ch == '．') ch = ' ';
        if (ch == ' ' && (cheatBuf.Length == 0 || cheatBuf.EndsWith(" ") || cheatBuf.EndsWith(","))) return;
        if ((ch >= '0' && ch <= '9') || ch == ',' || ch == ' ') { cheatBuf += ch; RefreshCheatUI(); }
    }

    // 「行,列」または「行,列,階」へ移動
    void CheatTeleport(string s)
    {
        var nums = new List<int>();
        foreach (var tok in s.Split(new[] { ',', ' ' }, System.StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(tok, out int v)) nums.Add(v);
        if (nums.Count < 2) { ShowNotice("「行 列」の形で入れてください（例: 5 12 または 5,12）"); return; }

        int newFloor = floorIdx;
        if (nums.Count >= 3 && floors.Length > 1) newFloor = Mathf.Clamp(nums[2] - 1, 0, floors.Length - 1);
        var target = floors[newFloor];
        int r = nums[0], c = nums[1];
        if (r < 1 || r > target.rows || c < 1 || c > target.cols)
        { ShowNotice($"範囲外です（行 1〜{target.rows}、列 1〜{target.cols}）"); return; }

        bool floorChanged = newFloor != floorIdx;
        floorIdx  = newFloor;
        playerRow = r; playerCol = c;
        if (floorChanged && !gravityCourse) BuildMaze();   // 2階建ては階ごとに作り直し
        UpdatePlayerTransform();
        UpdateTitle();
        cheatBuf = "";
        CloseCheatInput();
        ShowNotice($"({r},{c}) へ移動しました");

        if (!inHub) { cheatUsedThisRun = true; CheckGoal(); }
        CheckStuck();
    }

    void RefreshCheatUI()
    {
        if (cheatPanel == null) return;
        cheatPanel.SetActive(cheatMode);
        if (!cheatMode) return;

        if (!cheatInput)
        {
            cheatText.text = "チートモード ON（全能力使用可）　T：座標入力";
            return;
        }
        string floorHint = gravityCourse     ? " 階（1=下 2=上）"
                         : floors.Length > 1 ? " 階"
                                             : "";
        string here = floors.Length > 1 ? $"{playerRow},{playerCol},{floorIdx + 1}" : $"{playerRow},{playerCol}";
        cheatText.text = $"座標入力：<color=yellow>{cheatBuf}_</color>\n"
                       + $"行 列{floorHint}（空白かカンマ区切り）→ Enter　Esc：閉じる　T：チートOFF\n"
                       + $"<size=16>いま {here}　大きさ {cur.rows}行×{cur.cols}列</size>";
    }

    // Space：ハブなら宝箱からコース開始、コース中ならフロア切替
    void TryEnterCourse()
    {
        if (inHub)
        {
            int ti = cur.treasures.IndexOf(new Vector2Int(playerRow, playerCol));
            if (ti < 0) { ShowNotice("ここはコース入口ではありません"); return; }
            if (ti >= courses.Count) { StartCourse(ti); return; }   // 未用意（お知らせだけ）
            hubChest       = new Vector2Int(playerRow, playerCol);
            hubEnterFacing = facing;
            StartCourse(ti);
            return;
        }

        if (gravityCourse)
        {
            PushHistory();
            floorIdx = 1 - floorIdx;
            // 新しい側の外に出てしまう場合は端に寄せる
            playerRow = Mathf.Clamp(playerRow, 1, cur.rows);
            playerCol = Mathf.Clamp(playerCol, 1, cur.cols);
            UpdatePlayerTransform();
            UpdateTitle();
            ShowNotice(floorIdx == 0 ? "重力：下向き（下の迷路）" : "重力：上向き（上の迷路）");
            CheckGoal();
            return;
        }

        if (floors.Length < 2) { ShowNotice("Esc でハブに戻れます"); return; }
        if (!activePortals.Contains(new Vector2Int(playerRow, playerCol)))
        { ShowNotice("ここでは階を移動できません"); return; }

        PushHistory();
        floorIdx = 1 - floorIdx;
        BuildMaze();
        UpdateTitle();
        CheckGoal();
    }

    void TryMove()
    {
        if (HasWall(playerRow, playerCol, facing)) return;
        int nr = playerRow + DR[facing];
        int nc = playerCol + DC[facing];
        if (nr < 1 || nr > cur.rows || nc < 1 || nc > cur.cols) return;

        if (!gravityCourse)
        {
            // 矢印の床：矢印の向きにしか出られない
            if (cur.arrows.TryGetValue(new Vector2Int(playerRow, playerCol), out int adir) && ArrowDir(adir) != facing)
            { ShowNotice("矢印の向きにしか進めない"); return; }
            // 閉まっている扉
            if (cur.doors.TryGetValue(new Vector2Int(nr, nc), out int dcol) && !doorOpen[dcol])
            { ShowNotice($"{SwitchName[dcol]}の扉が閉まっている"); return; }
        }
        PushHistory();
        StartCoroutine(MoveAnim(nr, nc));
    }

    // スイッチに乗ったら同じ色の扉を開け閉め
    void TrySwitch()
    {
        if (gravityCourse) return;
        if (!cur.switches.TryGetValue(new Vector2Int(playerRow, playerCol), out int scol)) return;
        doorOpen[scol] = !doorOpen[scol];
        foreach (var kv in doorBoxes)
            if (kv.Key != null && kv.Value == scol) kv.Key.SetActive(!doorOpen[scol]);
        ShowNotice($"{SwitchName[scol]}の扉が{(doorOpen[scol] ? "開いた" : "閉まった")}");
    }

    // 回転スイッチに乗ったら全部の矢印を右に90°
    void TryRotate()
    {
        if (gravityCourse) return;
        if (!cur.rotators.ContainsKey(new Vector2Int(playerRow, playerCol))) return;
        if (inHub && !HasAbility(HubAbility.Rotate))
        {
            int ci = courses.FindIndex(co => co.unlock == HubAbility.Rotate);
            ShowNotice("回転スイッチはまだ使えない" + (ci >= 0 ? $"（{CourseName(ci)}をクリアすると使える）" : ""));
            return;
        }
        arrowRot = (arrowRot + 1) % 4;
        foreach (var kv in arrowObjs)
            if (kv.Key != null) kv.Key.transform.rotation = Quaternion.Euler(0f, FaceAngle[ArrowDir(kv.Value)], 0f);
        ShowNotice("矢印が右に90°回った");
    }

    IEnumerator MoveAnim(int nr, int nc)
    {
        isMoving = true;
        float cs = cellSize;
        Vector3 from = playerTf.position;
        Vector3 to   = CellWorldPos(nr, nc);
        float t = 0f, dur = 0.12f;
        while (t < dur) { t += Time.deltaTime; playerTf.position = Vector3.Lerp(from, to, t / dur); yield return null; }
        playerRow = nr; playerCol = nc;
        playerTf.position = to;
        isMoving = false;

        TrySwitch();
        TryRotate();
        if (TryWarp()) yield break;

        if (inHub)
        {
            int ti = cur.treasures.IndexOf(new Vector2Int(playerRow, playerCol));
            if (ti >= 0)
            {
                string nm = ti < courses.Count && !string.IsNullOrEmpty(courses[ti].courseName)
                          ? courses[ti].courseName : $"コース{ti + 1}";
                ShowNotice($"{nm}（{ti + 1}番）　Space でスタート");
            }
        }
        else CheckGoal();
        CheckStuck();
    }

    // 星に乗ったら同じ色のもう1つへ（向きはそのまま）。ハブではワープ解放後のみ
    bool TryWarp()
    {
        if (gravityCourse) return false;
        var here = new Vector2Int(playerRow, playerCol);
        int wc = WarpColorAt(cur, here);
        if (wc < 0 || cur.warps[wc].Count != 2) return false;

        if (inHub && !HasAbility(HubAbility.Warp))
        {
            int ci = courses.FindIndex(co => co.unlock == HubAbility.Warp);
            string by = ci >= 0 ? $"（{CourseName(ci)}をクリアすると使える）" : "";
            ShowNotice($"{WarpName[wc]}の星：ワープはまだ使えない{by}");
            return false;
        }

        var dest = cur.warps[wc][0] == here ? cur.warps[wc][1] : cur.warps[wc][0];
        StartCoroutine(WarpAnim(dest, wc));
        return true;
    }

    IEnumerator WarpAnim(Vector2Int dest, int wc)
    {
        isMoving = true;
        float fov = firstPersonCam.fieldOfView;
        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        { firstPersonCam.fieldOfView = Mathf.Lerp(fov, 140f, t / 0.15f); yield return null; }

        playerRow = dest.x; playerCol = dest.y;
        UpdatePlayerTransform();

        for (float t = 0f; t < 0.15f; t += Time.deltaTime)
        { firstPersonCam.fieldOfView = Mathf.Lerp(140f, fov, t / 0.15f); yield return null; }
        firstPersonCam.fieldOfView = fov;
        isMoving = false;

        ShowNotice($"{WarpName[wc]}の星でワープ！");
        if (!inHub) CheckGoal();
        CheckStuck();
    }

    string CourseName(int i)
        => i >= 0 && i < courses.Count && !string.IsNullOrEmpty(courses[i].courseName)
           ? courses[i].courseName : $"コース{i + 1}";

    void CheckGoal()
    {
        if (inHub || cleared) return;
        if (floorIdx + 1 != goalFloor) return;
        if (playerRow == cur.goal.x && playerCol == cur.goal.y) OnGoal();
    }

    IEnumerator TurnAnim(int dir)
    {
        isMoving = true;
        int newFacing = dir == 2 ? (facing + 2) % 4 : (facing + dir + 4) % 4;

        float fromAngle = FaceAngle[facing];
        float toAngle   = fromAngle + (dir == 2 ? 180f : dir * 90f);

        float roll = RollAngle;
        float t = 0f, dur = dir == 2 ? 0.15f : 0.1f;
        while (t < dur)
        {
            t += Time.deltaTime;
            playerTf.rotation = Quaternion.Euler(0f, Mathf.Lerp(fromAngle, toAngle, t / dur), roll);
            yield return null;
        }
        facing = newFacing;
        playerTf.rotation = Quaternion.Euler(0f, FaceAngle[facing], roll);
        isMoving = false;
    }

    bool HasWall(int row, int col, int dir)
    {
        int r = row - 1, c = col - 1;
        if (dir == 0) return row == 1         || cur.V[r - 1, c];
        if (dir == 1) return col == cur.cols  || cur.H[r,     c];
        if (dir == 2) return row == cur.rows  || cur.V[r,     c];
        if (dir == 3) return col == 1         || cur.H[r, c - 1];
        return true;
    }

    // ════════════════════════════════════════════════════
    //  ゴール
    // ════════════════════════════════════════════════════
    void OnGoal()
    {
        cleared = true;
        clearExtra = "";
        if (cheatUsedThisRun)
            clearExtra = "\n（チートで移動したので、クリア・王冠は記録しません）";
        else if (currentCourse >= 0)
        {
            var co = courses[currentCourse];
            bool firstClear = clearedCourses.Add(currentCourse);
            if (firstClear && co.unlock != HubAbility.None)
                clearExtra += $"\nハブで「{AbilityName(co.unlock)}」が使えるようになった！";

            if (crowns.Contains(currentCourse)) clearExtra += "\n王冠：獲得済み";
            else if (!mapUsed) { crowns.Add(currentCourse); clearExtra += "\n王冠ゲット！（マップ未使用）"; }
            else               clearExtra += "\nマップを見ずにクリアすると王冠";
            SaveProgress();
        }
        StartCoroutine(ShowClear(Time.time - startTime));
    }

    IEnumerator ShowClear(float elapsed)
    {
        yield return new WaitForEndOfFrame();

        int m  = (int)(elapsed / 60);
        int s  = (int)(elapsed % 60);
        int ms = (int)((elapsed % 1f) * 100);

        var cgo = new GameObject("ClearCanvas");
        var cv  = cgo.AddComponent<Canvas>();
        cv.renderMode   = RenderMode.ScreenSpaceOverlay;
        cv.sortingOrder = 100;
        cgo.AddComponent<UnityEngine.UI.CanvasScaler>();
        cgo.AddComponent<UnityEngine.UI.GraphicRaycaster>();
        EnsureEventSystem();

        var panel = new GameObject("ClearPanel");
        panel.transform.SetParent(cgo.transform, false);
        var img = panel.AddComponent<UnityEngine.UI.Image>();
        img.color = new Color(0f, 0f, 0f, 0.85f);
        var prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.12f, 0.1f);
        prt.anchorMax = new Vector2(0.88f, 0.84f);
        prt.offsetMin = prt.offsetMax = Vector2.zero;

        string nm = currentCourse >= 0 && currentCourse < courses.Count
                    && !string.IsNullOrEmpty(courses[currentCourse].courseName)
                  ? courses[currentCourse].courseName : $"コース{currentCourse + 1}";

        var tgo = new GameObject("ClearText");
        tgo.transform.SetParent(panel.transform, false);
        var txt = tgo.AddComponent<UnityEngine.UI.Text>();
        txt.font      = builtinFont;
        txt.fontSize  = 32;
        txt.color     = Color.yellow;
        txt.alignment = UnityEngine.TextAnchor.MiddleCenter;
        // 文字はボタンより上の枠に収める（行が多い・画面が小さいときは自動で小さくなる）
        txt.horizontalOverflow = UnityEngine.HorizontalWrapMode.Wrap;
        txt.verticalOverflow   = UnityEngine.VerticalWrapMode.Truncate;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize    = 10;
        txt.resizeTextMaxSize    = 32;
        txt.text      = $"クリア！ おめでとう！\n{nm}\nタイム  {m:00}:{s:00}.{ms:00}"
                      + (clearExtra.Length > 0 ? $"\n{clearExtra.TrimStart('\n')}" : "");
        var trt = tgo.GetComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 0.3f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.offsetMin = new Vector2(12f, 0f);
        trt.offsetMax = new Vector2(-12f, -8f);

        // ボタンは下に横並び（文字と重ならない）
        MakeButton(panel.transform, "もう一度  (R)", 0.14f, new Vector2(220f, 52f),
                   new Color(1f, 0.85f, 0.1f), () => StartCourse(currentCourse), 0.28f);
        MakeButton(panel.transform, "ハブに戻る  (C)", 0.14f, new Vector2(220f, 52f),
                   new Color(0.85f, 0.85f, 0.85f), EnterHub, 0.72f);

        clearOverlay = cgo;
    }

    void MakeButton(Transform parent, string label, float anchorY, Vector2 size, Color col, System.Action onClick,
                    float anchorX = 0.5f)
    {
        var bgo = new GameObject("Button_" + label);
        bgo.transform.SetParent(parent, false);
        var img = bgo.AddComponent<UnityEngine.UI.Image>();
        img.color = col;
        var btn = bgo.AddComponent<UnityEngine.UI.Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(() => onClick());
        var brt = bgo.GetComponent<RectTransform>();
        brt.anchorMin = brt.anchorMax = new Vector2(anchorX, anchorY);
        brt.pivot     = new Vector2(0.5f, 0.5f);
        brt.sizeDelta = size;
        brt.anchoredPosition = Vector2.zero;

        var lgo = new GameObject("Label");
        lgo.transform.SetParent(bgo.transform, false);
        var lt = lgo.AddComponent<UnityEngine.UI.Text>();
        lt.font      = builtinFont;
        lt.fontSize  = 26;
        lt.fontStyle = UnityEngine.FontStyle.Bold;
        lt.color     = Color.black;
        lt.alignment = UnityEngine.TextAnchor.MiddleCenter;
        lt.text      = label;
        var lrt = lgo.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = lrt.offsetMax = Vector2.zero;
    }

    void EnsureEventSystem()
    {
        if (Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<UnityEngine.EventSystems.EventSystem>();
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }
    }

    // ════════════════════════════════════════════════════
    //  UI
    // ════════════════════════════════════════════════════
    void SetupUI()
    {
        var cgo = new GameObject("MazeUI3D");
        uiRoot = cgo;
        var c = cgo.AddComponent<Canvas>();
        c.renderMode   = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = 50;
        cgo.AddComponent<UnityEngine.UI.CanvasScaler>();
        cgo.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        // 下部：操作説明
        var tgo = new GameObject("Info");
        tgo.transform.SetParent(cgo.transform, false);
        infoText = tgo.AddComponent<UnityEngine.UI.Text>();
        infoText.font      = builtinFont;
        infoText.fontSize  = 20;
        infoText.color     = Color.white;
        infoText.alignment = UnityEngine.TextAnchor.LowerLeft;
        var rt = tgo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero; rt.anchorMax = new Vector2(1f, 0f);
        rt.offsetMin = new Vector2(10, 8); rt.offsetMax = new Vector2(-10, 40);

        // 左上：現在地名（白背景）
        var fbg = new GameObject("TitleBG");
        fbg.transform.SetParent(cgo.transform, false);
        var fbgImg = fbg.AddComponent<UnityEngine.UI.Image>();
        fbgImg.color = new Color(1f, 1f, 1f, 0.95f);
        var fbgRt = fbg.GetComponent<RectTransform>();
        fbgRt.anchorMin = fbgRt.anchorMax = new Vector2(0f, 1f);
        fbgRt.pivot = new Vector2(0f, 1f);
        fbgRt.anchoredPosition = new Vector2(12f, -12f);
        fbgRt.sizeDelta = new Vector2(190f, 42f);

        var fgo = new GameObject("TitleText");
        fgo.transform.SetParent(fbg.transform, false);
        titleText = fgo.AddComponent<UnityEngine.UI.Text>();
        titleText.font      = builtinFont;
        titleText.fontSize  = 26;
        titleText.color     = Color.red;
        titleText.fontStyle = UnityEngine.FontStyle.Bold;
        titleText.alignment = UnityEngine.TextAnchor.MiddleCenter;
        titleText.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
        var frt = fgo.GetComponent<RectTransform>();
        frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
        frt.offsetMin = frt.offsetMax = Vector2.zero;

        // 画面下中央：お知らせ
        var ngo = new GameObject("Notice");
        ngo.transform.SetParent(cgo.transform, false);
        noticeText = ngo.AddComponent<UnityEngine.UI.Text>();
        noticeText.font      = builtinFont;
        noticeText.fontSize  = 24;
        noticeText.fontStyle = UnityEngine.FontStyle.Bold;
        noticeText.color     = new Color(1f, 0.9f, 0.2f);
        noticeText.alignment = UnityEngine.TextAnchor.LowerCenter;
        noticeText.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
        var nrt = ngo.GetComponent<RectTransform>();
        nrt.anchorMin = new Vector2(0f, 0f); nrt.anchorMax = new Vector2(1f, 0f);
        nrt.pivot = new Vector2(0.5f, 0f);
        nrt.sizeDelta = new Vector2(0f, 40f);
        nrt.anchoredPosition = new Vector2(0f, 52f);

        // 上中央：チートモード表示／座標入力
        cheatPanel = new GameObject("CheatPanel");
        cheatPanel.transform.SetParent(cgo.transform, false);
        cheatPanel.AddComponent<UnityEngine.UI.Image>().color = new Color(0.35f, 0f, 0.35f, 0.85f);
        var crt = cheatPanel.GetComponent<RectTransform>();
        crt.anchorMin = crt.anchorMax = new Vector2(0.5f, 1f);
        crt.pivot     = new Vector2(0.5f, 1f);
        crt.sizeDelta = new Vector2(560f, 86f);
        crt.anchoredPosition = new Vector2(0f, -12f);

        var ctg = new GameObject("CheatText");
        ctg.transform.SetParent(cheatPanel.transform, false);
        cheatText = ctg.AddComponent<UnityEngine.UI.Text>();
        cheatText.font      = builtinFont;
        cheatText.fontSize  = 20;
        cheatText.color     = Color.white;
        cheatText.alignment = UnityEngine.TextAnchor.MiddleCenter;
        cheatText.supportRichText = true;
        cheatText.horizontalOverflow = UnityEngine.HorizontalWrapMode.Overflow;
        cheatText.verticalOverflow   = UnityEngine.VerticalWrapMode.Overflow;
        var ctrt = ctg.GetComponent<RectTransform>();
        ctrt.anchorMin = Vector2.zero; ctrt.anchorMax = Vector2.one;
        ctrt.offsetMin = ctrt.offsetMax = Vector2.zero;
        cheatPanel.SetActive(false);
    }

    void UpdateTitle()
    {
        if (titleText == null) return;
        if (inHub) titleText.text = "ハブ迷路";
        else
        {
            string nm = currentCourse >= 0 && currentCourse < courses.Count
                        && !string.IsNullOrEmpty(courses[currentCourse].courseName)
                      ? courses[currentCourse].courseName : $"コース{currentCourse + 1}";
            titleText.text = gravityCourse   ? $"{nm}  {(floorIdx == 0 ? "下" : "上")}"
                           : floors.Length > 1 ? $"{nm}  {floorIdx + 1}階"
                                               : nm;
        }
    }

    void UpdateInfo()
    {
        if (infoText == null) return;
        infoText.text = inHub
            ? "W:前進  A:左  D:右  S:180°  R:一手戻る  Space:コース開始（宝箱の上で）  M:マップ"
            : gravityCourse
            ? "W:前進  A:左  D:右  S:180°  R:一手戻る  Space:重力を反転  M:マップ  Esc:ハブ"
            : floors.Length > 1
            ? "W:前進  A:左  D:右  S:180°  R:一手戻る  Space:階を移動（赤ブロック）  M:マップ  Esc:ハブ"
            : "W:前進  A:左  D:右  S:180°  R:一手戻る  M:マップ  Esc:ハブに戻る";
    }

    // seconds 秒で消える（0 以下なら消さない＝詰みのお知らせ用）
    void ShowNotice(string msg, float seconds = 3f)
    {
        if (noticeText == null) return;
        noticeText.text = msg;
        CancelInvoke(nameof(ClearNotice));
        if (seconds > 0f) Invoke(nameof(ClearNotice), seconds);
    }

    // ════════════════════════════════════════════════════
    //  一手戻る（R）と詰みの検出
    // ════════════════════════════════════════════════════
    struct Snap { public int row, col, facing, floor, rot; public bool[] doors; }
    List<Snap> history = new List<Snap>();
    const int MaxHistory = 500;

    void ClearHistory() => history.Clear();

    // 動く直前に呼ぶ（前進・階の移動・重力反転）
    void PushHistory()
    {
        history.Add(new Snap { row = playerRow, col = playerCol, facing = facing, floor = floorIdx,
                               rot = arrowRot, doors = (bool[])doorOpen.Clone() });
        if (history.Count > MaxHistory) history.RemoveAt(0);
    }

    void UndoStep()
    {
        if (history.Count == 0) { ShowNotice("これ以上戻れません"); return; }
        var s = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        playerRow = s.row; playerCol = s.col; facing = s.facing; floorIdx = s.floor;
        arrowRot = s.rot; doorOpen = (bool[])s.doors.Clone();
        BuildMaze();               // 扉・矢印・階の見た目を戻す
        UpdatePlayerTransform();
        UpdateTitle();
        ShowNotice("一手戻った");
        CheckStuck();
    }

    // もうゴール（ハブでは宝箱）に着けないなら知らせる。1枚の迷路だけ（重力・2階建ては調べない）
    bool stuck = false;   // 詰み中（ほかのお知らせが消えたあとも詰みの文を出し続ける）
    const string StuckMsg = "詰みました… R で一手ずつ戻ってください";

    void CheckStuck()
    {
        stuck = !cleared && !gravityCourse && floors.Length == 1 && !CanReachTarget();
        if (stuck) ShowNotice(StuckMsg, 0f);
    }

    bool CanReachTarget()
    {
        var d = cur;
        var targets = new HashSet<Vector2Int>();
        if (inHub) foreach (var t in d.treasures) targets.Add(t);
        else       targets.Add(d.goal);
        if (targets.Count == 0) return true;

        bool warpOk = !inHub || HasAbility(HubAbility.Warp);
        bool rotOk  = !inHub || HasAbility(HubAbility.Rotate);
        int mask0 = 0;
        for (int i = 0; i < doorOpen.Length; i++) if (doorOpen[i]) mask0 |= 1 << i;

        // 状態 = (行, 列, 矢印の回転, 扉の開閉)
        var seen  = new HashSet<(int, int, int, int)>();
        var queue = new Queue<(int, int, int, int)>();
        var s0 = (playerRow, playerCol, arrowRot, mask0);
        seen.Add(s0); queue.Enqueue(s0);
        while (queue.Count > 0)
        {
            var (r, c, rot, mask) = queue.Dequeue();
            if (targets.Contains(new Vector2Int(r, c))) return true;
            for (int dir = 0; dir < 4; dir++)
            {
                if (HasWall(r, c, dir)) continue;
                if (d.arrows.TryGetValue(new Vector2Int(r, c), out int a) && (a + rot) % 4 != dir) continue;
                int nr = r + DR[dir], nc = c + DC[dir];
                if (nr < 1 || nr > d.rows || nc < 1 || nc > d.cols) continue;
                var np = new Vector2Int(nr, nc);
                if (d.doors.TryGetValue(np, out int dc) && (mask & (1 << dc)) == 0) continue;
                int nrot = rot, nmask = mask;
                if (d.switches.TryGetValue(np, out int sc)) nmask ^= 1 << sc;
                if (rotOk && d.rotators.ContainsKey(np)) nrot = (nrot + 1) % 4;
                int wc = WarpColorAt(d, np);
                if (warpOk && wc >= 0 && d.warps[wc].Count == 2)
                    np = d.warps[wc][0] == np ? d.warps[wc][1] : d.warps[wc][0];
                var ns = (np.x, np.y, nrot, nmask);
                if (seen.Add(ns)) queue.Enqueue(ns);
            }
        }
        return false;
    }

    void ClearNotice() { if (noticeText != null) noticeText.text = stuck ? StuckMsg : ""; }

    // ════════════════════════════════════════════════════
    //  マップ表示（M）
    // ════════════════════════════════════════════════════
    void ToggleMap()
    {
        if (mapOverlay != null) { Destroy(mapOverlay); mapOverlay = null; return; }
        if (cleared) return;
        if (!inHub) mapUsed = true;   // コース中に開いたら今回は王冠なし

        var tex = BuildMapTexture();

        var cgo = new GameObject("MapOverlay");
        var cv  = cgo.AddComponent<Canvas>();
        cv.renderMode   = RenderMode.ScreenSpaceOverlay;
        cv.sortingOrder = 90;
        cgo.AddComponent<UnityEngine.UI.CanvasScaler>();

        var dim = new GameObject("Dim");
        dim.transform.SetParent(cgo.transform, false);
        dim.AddComponent<UnityEngine.UI.Image>().color = new Color(0f, 0f, 0f, 0.6f);
        var drt = dim.GetComponent<RectTransform>();
        drt.anchorMin = Vector2.zero; drt.anchorMax = Vector2.one;
        drt.offsetMin = drt.offsetMax = Vector2.zero;

        float aspect = (float)tex.width / tex.height;
        float maxW = Screen.width  * 0.9f;
        float maxH = Screen.height * 0.74f;
        float mapW = maxW, mapH = maxW / aspect;
        if (mapH > maxH) { mapH = maxH; mapW = mapH * aspect; }

        var mgo = new GameObject("Map");
        mgo.transform.SetParent(cgo.transform, false);
        var raw = mgo.AddComponent<UnityEngine.UI.RawImage>();
        raw.texture = tex;
        var mrt = mgo.GetComponent<RectTransform>();
        mrt.anchorMin = mrt.anchorMax = new Vector2(0.5f, 0.5f);
        mrt.sizeDelta = new Vector2(mapW, mapH);
        mrt.anchoredPosition = new Vector2(0f, -26f);

        var tgo = new GameObject("MapTitle");
        tgo.transform.SetParent(cgo.transform, false);
        var tt = tgo.AddComponent<UnityEngine.UI.Text>();
        tt.font      = builtinFont;
        tt.fontSize  = 28;
        tt.fontStyle = UnityEngine.FontStyle.Bold;
        tt.color     = Color.red;
        tt.alignment = UnityEngine.TextAnchor.MiddleCenter;
        tt.text      = (inHub ? "ハブ迷路" : titleText.text) + " マップ    M：閉じる";
        var ttrt = tgo.GetComponent<RectTransform>();
        ttrt.anchorMin = new Vector2(0f, 1f); ttrt.anchorMax = new Vector2(1f, 1f);
        ttrt.pivot     = new Vector2(0.5f, 1f);
        ttrt.sizeDelta = new Vector2(0f, 44f);
        ttrt.anchoredPosition = new Vector2(0f, -30f);

        // 凡例（矢印は今の向きで描いてある）
        var lgo = new GameObject("MapLegend");
        lgo.transform.SetParent(cgo.transform, false);
        var lg = lgo.AddComponent<UnityEngine.UI.Text>();
        lg.font      = builtinFont;
        lg.fontSize  = 18;
        lg.color     = Color.white;
        lg.alignment = UnityEngine.TextAnchor.MiddleCenter;
        lg.supportRichText = true;
        lg.horizontalOverflow = HorizontalWrapMode.Overflow;
        lg.text = (inHub ? "<color=#FFC814>■番号＝コース（王冠＝王冠ゲット済み）</color>  " : "")
                + (gravityCourse ? "" : "<color=#AAAAAA>→矢印（今の向き。この向きにしか出られない）</color>  ")
                + "<color=#1E5AE6>▲自分</color>";
        var lrt = lgo.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0f, 0f); lrt.anchorMax = new Vector2(1f, 0f);
        lrt.pivot     = new Vector2(0.5f, 0f);
        lrt.sizeDelta = new Vector2(0f, 30f);
        lrt.anchoredPosition = new Vector2(0f, 14f);

        mapOverlay = cgo;
    }

    // ── マップ用：小さな数字（3×5 の点）と王冠 ──
    static readonly string[] Digit3x5 = {
        "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
        "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111"
    };

    // マス (r,c) の真ん中に番号を書く。onCrown なら王冠の帯のあたりに少し小さく
    static void MapNumber(Color32[] px, int W, int H, int cs, int r, int c, int n, Color32 col, bool onCrown)
    {
        string s = n.ToString();
        int sc = onCrown ? Mathf.Max(1, cs / 15) : Mathf.Max(1, cs / (s.Length > 1 ? 12 : 10));
        int w = s.Length * 3 * sc + (s.Length - 1) * sc, h = 5 * sc;
        int x0 = (c - 1) * cs + (cs - w) / 2;
        int cyc = H - r * cs + (onCrown ? (int)(cs * 0.33f) : cs / 2);
        int top = cyc + h / 2;
        for (int k = 0; k < s.Length; k++)
        {
            string g = Digit3x5[s[k] - '0'];
            for (int gy = 0; gy < 5; gy++)
            for (int gx = 0; gx < 3; gx++)
            {
                if (g[gy * 3 + gx] != '1') continue;
                for (int yy = 0; yy < sc; yy++)
                for (int xx = 0; xx < sc; xx++)
                {
                    int x = x0 + k * 4 * sc + gx * sc + xx, y = top - gy * sc - yy - 1;
                    if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = col;
                }
            }
        }
    }

    // マス (r,c) に王冠（帯＋3つの山）
    static void MapCrown(Color32[] px, int W, int H, int cs, int r, int c, Color32 col)
    {
        int x0 = (c - 1) * cs, y0 = H - r * cs;
        for (int y = y0; y < y0 + cs; y++)
        for (int x = x0; x < x0 + cs; x++)
        {
            float u = (x + 0.5f - x0) / cs, v = (y + 0.5f - y0) / cs;
            if (u < 0.1f || u > 0.9f || v < 0.12f) continue;
            float d = Mathf.Min(Mathf.Abs(u - 0.1f), Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Abs(u - 0.9f)));
            float topV = 0.9f - 0.4f * Mathf.Min(d / 0.2f, 1f);   // 山の先 0.9、谷 0.5
            if (v <= topV && x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = col;
        }
    }

    Texture2D BuildMapTexture()
    {
        int rows = cur.rows, cols = cur.cols, cs = 30;
        int W = cols * cs, H = rows * cs;
        var tex = new Texture2D(W, H);
        tex.filterMode = FilterMode.Point;
        var px = new Color32[W * H];

        Color32 floorC   = new Color32(240, 240, 240, 255);
        Color32 wallC    = new Color32(0, 0, 0, 255);
        Color32 chestC   = new Color32(255, 200, 20, 255);
        Color32 goalC    = new Color32(255, 215, 0, 255);
        Color32 playerC  = new Color32(30, 90, 230, 255);

        for (int i = 0; i < px.Length; i++) px[i] = floorC;

        void SetPx(int x, int y, Color32 col)
        { if (x >= 0 && x < W && y >= 0 && y < H) px[y * W + x] = col; }

        void FillCell(int r, int c, Color32 col, int inset)
        {
            int x0 = (c - 1) * cs, y0 = H - r * cs;
            for (int y = y0 + inset; y < y0 + cs - inset; y++)
            for (int x = x0 + inset; x < x0 + cs - inset; x++) SetPx(x, y, col);
        }

        // マスの中に矢印（棒＋三角）を描く。dir の向き（0=北 1=東 2=南 3=西）を指す
        void MapArrow(int r, int c, int dir, Color32 col)
        {
            float cx = (c - 1) * cs + cs * 0.5f, cy = H - r * cs + cs * 0.5f;
            float fx = DC[dir], fy = -DR[dir];
            float sw = Mathf.Max(1.5f, cs * 0.09f);
            int x0 = (c - 1) * cs, y0 = H - r * cs;
            for (int y = y0; y < y0 + cs; y++)
            for (int x = x0; x < x0 + cs; x++)
            {
                float qx = x + 0.5f - cx, qy = y + 0.5f - cy;
                float u = qx * fx + qy * fy;      // 矢印の向きに沿った位置
                float v = -qx * fy + qy * fx;     // 横方向
                bool shaft = u >= -cs * 0.38f && u <= cs * 0.05f && Mathf.Abs(v) <= sw;
                bool head  = u >= 0f && u <= cs * 0.42f && Mathf.Abs(v) <= (cs * 0.42f - u) * 0.75f;
                if (shaft || head) SetPx(x, y, col);
            }
        }

        // ハブ：コース入口は黄色の四角に番号。王冠を取ったコースは黄色の王冠に番号
        for (int i = 0; i < cur.treasures.Count; i++)
        {
            var t = cur.treasures[i];
            bool cr = inHub && crowns.Contains(i);
            if (cr) MapCrown(px, W, H, cs, t.x, t.y, chestC);
            else    FillCell(t.x, t.y, chestC, 0);
            if (inHub) MapNumber(px, W, H, cs, t.x, t.y, i + 1, new Color32(90, 55, 0, 255), cr);
        }
        for (int w = 0; w < cur.warps.Length; w++)
            foreach (var p in cur.warps[w]) FillCell(p.x, p.y, WarpCol[w], 4);
        if (!gravityCourse)
        {
            // 扉（閉＝マス全体、開＝小さく）／スイッチ（中くらい）／矢印（向きがわかる矢印の形）
            foreach (var kv in cur.doors)
                FillCell(kv.Key.x, kv.Key.y, SwitchCol[kv.Value], doorOpen[kv.Value] ? 7 : 1);
            foreach (var kv in cur.switches)
                FillCell(kv.Key.x, kv.Key.y, SwitchCol[kv.Value], 5);
            foreach (var kv in cur.rotators)
                FillCell(kv.Key.x, kv.Key.y, RotateCol, 6);
            foreach (var kv in cur.arrows)
                MapArrow(kv.Key.x, kv.Key.y, ArrowDir(kv.Value), new Color32(60, 60, 60, 255));
        }
        if (!inHub)
        {
            Color32 portalC = new Color32(230, 30, 30, 255);
            foreach (var pt in activePortals)
                if (pt.x >= 1 && pt.x <= rows && pt.y >= 1 && pt.y <= cols) FillCell(pt.x, pt.y, portalC, 0);
            if (floorIdx + 1 == goalFloor && cur.goal.x <= rows && cur.goal.y <= cols)
                FillCell(cur.goal.x, cur.goal.y, goalC, 0);
        }

        // 反対側（重力コースのもう一枚）の壁を薄いグレーで
        if (gravityCourse)
        {
            var other = floors[1 - floorIdx];
            Color32 ghost = new Color32(170, 180, 200, 255);
            for (int r = 1; r <= Mathf.Min(rows, other.rows); r++)
            for (int c = 1; c <= Mathf.Min(cols, other.cols) - 1; c++)
            {
                if (!other.H[r - 1, c - 1]) continue;
                int x = c * cs, y0 = H - r * cs;
                for (int y = y0; y < y0 + cs; y++) { SetPx(x - 1, y, ghost); SetPx(x, y, ghost); }
            }
            for (int r = 1; r <= Mathf.Min(rows, other.rows) - 1; r++)
            for (int c = 1; c <= Mathf.Min(cols, other.cols); c++)
            {
                if (!other.V[r - 1, c - 1]) continue;
                int y = H - r * cs, x0 = (c - 1) * cs;
                for (int x = x0; x < x0 + cs; x++) { SetPx(x, y - 1, ghost); SetPx(x, y, ghost); }
            }
        }

        // 縦壁
        for (int r = 1; r <= rows; r++)
        for (int c = 1; c <= cols - 1; c++)
        {
            if (!cur.H[r - 1, c - 1]) continue;
            int x = c * cs, y0 = H - r * cs;
            for (int y = y0; y < y0 + cs; y++) { SetPx(x - 1, y, wallC); SetPx(x, y, wallC); }
        }
        // 横壁
        for (int r = 1; r <= rows - 1; r++)
        for (int c = 1; c <= cols; c++)
        {
            if (!cur.V[r - 1, c - 1]) continue;
            int y = H - r * cs, x0 = (c - 1) * cs;
            for (int x = x0; x < x0 + cs; x++) { SetPx(x, y - 1, wallC); SetPx(x, y, wallC); }
        }
        // 外周
        for (int x = 0; x < W; x++) { SetPx(x, 0, wallC); SetPx(x, 1, wallC); SetPx(x, H - 1, wallC); SetPx(x, H - 2, wallC); }
        for (int y = 0; y < H; y++) { SetPx(0, y, wallC); SetPx(1, y, wallC); SetPx(W - 1, y, wallC); SetPx(W - 2, y, wallC); }

        // 現在地（三角形・頂点が向いている方向）
        {
            float cx = (playerCol - 1) * cs + cs * 0.5f;
            float cy = H - playerRow * cs + cs * 0.5f;
            float half = cs * 0.5f - 1.5f;

            float fx = 0f, fy = 0f;
            switch (facing)
            {
                case 0: fy =  1f; break;
                case 1: fx =  1f; break;
                case 2: fy = -1f; break;
                case 3: fx = -1f; break;
            }
            float pxv = -fy, pyv = fx;

            float ax = cx + fx * half,               ay = cy + fy * half;
            float bx = cx - fx * half + pxv * half,  by = cy - fy * half + pyv * half;
            float cx2 = cx - fx * half - pxv * half, cy2 = cy - fy * half - pyv * half;

            float minX = Mathf.Min(ax, Mathf.Min(bx, cx2)), maxX = Mathf.Max(ax, Mathf.Max(bx, cx2));
            float minY = Mathf.Min(ay, Mathf.Min(by, cy2)), maxY = Mathf.Max(ay, Mathf.Max(by, cy2));

            float Sign(float x1, float y1, float x2, float y2, float x3, float y3)
                => (x1 - x3) * (y2 - y3) - (x2 - x3) * (y1 - y3);

            for (int y = Mathf.FloorToInt(minY); y <= Mathf.CeilToInt(maxY); y++)
            for (int x = Mathf.FloorToInt(minX); x <= Mathf.CeilToInt(maxX); x++)
            {
                float qx = x + 0.5f, qy = y + 0.5f;
                float d1 = Sign(qx, qy, ax, ay, bx, by);
                float d2 = Sign(qx, qy, bx, by, cx2, cy2);
                float d3 = Sign(qx, qy, cx2, cy2, ax, ay);
                bool neg = (d1 < 0) || (d2 < 0) || (d3 < 0);
                bool pos = (d1 > 0) || (d2 > 0) || (d3 > 0);
                if (!(neg && pos)) SetPx(x, y, playerC);
            }
        }

        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // ════════════════════════════════════════════════════
    //  ユーティリティ（3D オブジェクト）
    // ════════════════════════════════════════════════════
    GameObject MakeFlat(Vector3 pos, float sx, float sz, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.transform.SetParent(transform);
        go.transform.position   = pos;
        go.transform.rotation   = Quaternion.Euler(90f, 0f, 0f);
        go.transform.localScale = new Vector3(sx, sz, 1f);
        Destroy(go.GetComponent<Collider>());
        SetColor(go, color);
        return go;
    }

    GameObject MakeBox(Vector3 pos, Vector3 scale, Color color)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.transform.SetParent(transform);
        go.transform.position   = pos;
        go.transform.localScale = scale;
        Destroy(go.GetComponent<Collider>());
        SetColor(go, color);
        return go;
    }

    // 床に描く矢印（棒＋三角）。dir の向き（0=北 1=東 2=南 3=西）を指す
    GameObject MakeFloorArrow(Vector3 pos, int dir, Color color)
    {
        float cs = cellSize;
        var root = new GameObject("FloorArrow");
        root.transform.SetParent(transform);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0f, FaceAngle[dir], 0f);   // ローカル +Z が矢印の先

        var shaft = GameObject.CreatePrimitive(PrimitiveType.Cube);
        shaft.transform.SetParent(root.transform, false);
        shaft.transform.localPosition = new Vector3(0f, 0f, -cs * 0.1f);
        shaft.transform.localScale    = new Vector3(cs * 0.12f, 0.02f, cs * 0.4f);
        Destroy(shaft.GetComponent<Collider>());
        SetColor(shaft, color);

        var head = new GameObject("Head");
        head.transform.SetParent(root.transform, false);
        var mesh = new Mesh();
        mesh.vertices = new[] {
            new Vector3(-0.25f, 0.01f, 0.08f) * cs,
            new Vector3( 0.25f, 0.01f, 0.08f) * cs,
            new Vector3( 0f,    0.01f, 0.38f) * cs,
        };
        mesh.triangles = new[] { 2, 1, 0, 0, 1, 2 };   // 両面
        mesh.RecalculateNormals();
        head.AddComponent<MeshFilter>().mesh = mesh;
        head.AddComponent<MeshRenderer>();
        SetColor(head, color);
        return root;
    }

    // 床に描く回転マーク（↻）：北から時計回りに 3/4 周の弧＋先端の三角
    GameObject MakeRotateMark(Vector3 pos, Color color)
    {
        float cs = cellSize, rIn = cs * 0.2f, rOut = cs * 0.33f;
        const int seg = 24;
        float span = Mathf.PI * 1.5f;
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float a = span * i / seg;
            var d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            v.Add(d * rIn); v.Add(d * rOut);
            if (i < seg) t.AddRange(new[] { i * 2, i * 2 + 1, i * 2 + 3, i * 2, i * 2 + 3, i * 2 + 2 });
        }
        var e   = new Vector3(Mathf.Sin(span), 0f, Mathf.Cos(span));
        var tan = new Vector3(Mathf.Cos(span), 0f, -Mathf.Sin(span));
        float w = rOut - rIn, mid = (rIn + rOut) * 0.5f;
        int b = v.Count;
        v.Add(e * (rIn - w * 0.6f)); v.Add(e * (rOut + w * 0.6f)); v.Add(e * mid + tan * w * 1.6f);
        t.AddRange(new[] { b, b + 1, b + 2 });
        int n = t.Count;
        for (int i = 0; i < n; i += 3) { t.Add(t[i + 2]); t.Add(t[i + 1]); t.Add(t[i]); }   // 両面

        var go = new GameObject("RotateMark");
        go.transform.SetParent(transform);
        go.transform.position = pos;
        var mesh = new Mesh { vertices = v.ToArray(), triangles = t.ToArray() };
        mesh.RecalculateNormals();
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>();
        SetColor(go, color);
        return go;
    }

    // ════════════════════════════════════════════════════
    //  ハブの宝箱の目印（立体）
    //   ローカル XY 平面に作り、-Z 側（プレイヤー側）から見る。LateUpdate でプレイヤーの方へ向く。
    //   目印だけ陰影のある Lit 材質＋専用ライト（ほかは Unlit なので影響しない）
    // ════════════════════════════════════════════════════
    Light iconLight;

    static CourseIcon IconOf(MazeCourse co)
    {
        if (co.icon != CourseIcon.Auto) return co.icon;
        switch (co.unlock)
        {
            case HubAbility.Warp:      return CourseIcon.Warp;
            case HubAbility.Gravity:   return CourseIcon.Gravity;
            case HubAbility.WallBreak: return CourseIcon.WallBreak;
            case HubAbility.Elevator:  return CourseIcon.Elevator;
            case HubAbility.Rotate:    return CourseIcon.Rotate;
        }
        return co.gravityFlip ? CourseIcon.Gravity : CourseIcon.None;
    }

    GameObject MakeCourseIcon(Vector3 pos, CourseIcon kind)
    {
        EnsureIconLight();
        var root = new GameObject("CourseIcon_" + kind);
        root.transform.SetParent(transform);
        root.transform.position = pos;
        var t = root.transform;

        switch (kind)
        {
            case CourseIcon.Warp:
            {
                // 輪のある星2つ ＋ 左の星から右の星への矢印
                IconPlanet(t, new Vector3(-0.55f, -0.3f, 0f), 0.3f,  new Color(0.25f, 0.45f, 1f));
                IconPlanet(t, new Vector3( 0.52f,  0.05f, 0f), 0.27f, new Color(0.95f, 0.3f, 0.25f));
                IconArc(t, new Vector3(-0.1f, -0.75f, 0f), 0.85f, 140f, 78f, 0.06f, 0.13f, Color.white);
                break;
            }
            case CourseIcon.Gravity:
            {
                // 上向き矢印（上）と下向き矢印（下）
                var up = new Color(0.2f, 0.6f, 1f); var down = new Color(1f, 0.35f, 0.2f);
                IconPart(t, PrimitiveType.Cube, new Vector3(0f,  0.25f, 0f), new Vector3(0.13f, 0.32f, 0.13f), up);
                IconCone(t, new Vector3(0f,  0.4f, 0f), Vector3.up,   0.2f, 0.26f, up);
                IconPart(t, PrimitiveType.Cube, new Vector3(0f, -0.25f, 0f), new Vector3(0.13f, 0.32f, 0.13f), down);
                IconCone(t, new Vector3(0f, -0.4f, 0f), Vector3.down, 0.2f, 0.26f, down);
                break;
            }
            case CourseIcon.Elevator:
            {
                // 箱 ＋ 正面に2枚の扉と ◀▶ / ▶◀ のボタン
                IconPart(t, PrimitiveType.Cube, Vector3.zero, new Vector3(0.9f, 1.1f, 0.7f), new Color(0.75f, 0.75f, 0.8f));
                var door = new Color(0.55f, 0.62f, 0.75f); var dark = new Color(0.15f, 0.15f, 0.2f);
                IconPart(t, PrimitiveType.Cube, new Vector3(-0.205f, -0.05f, -0.36f), new Vector3(0.39f, 0.9f, 0.03f), door);
                IconPart(t, PrimitiveType.Cube, new Vector3( 0.205f, -0.05f, -0.36f), new Vector3(0.39f, 0.9f, 0.03f), door);
                IconPart(t, PrimitiveType.Cube, new Vector3(0f, -0.05f, -0.37f), new Vector3(0.02f, 0.9f, 0.02f), dark);
                IconPart(t, PrimitiveType.Cube, new Vector3(0f, 0.48f, -0.36f), new Vector3(0.18f, 0.07f, 0.03f), new Color(1f, 0.6f, 0.1f));
                float s = 0.07f, zf = -0.385f;
                IconTriangle(t, new Vector3(-0.31f, 0f, zf), -1, s, dark);   // ◀ ▶（開く。間をあける）
                IconTriangle(t, new Vector3(-0.10f, 0f, zf),  1, s, dark);
                IconTriangle(t, new Vector3( 0.14f, 0f, zf),  1, s, dark);   // ▶◀（閉じる）
                IconTriangle(t, new Vector3( 0.27f, 0f, zf), -1, s, dark);
                break;
            }
            case CourseIcon.Rotate:
            {
                // 時計回りの矢印3本で円
                foreach (float a in new[] { 150f, 30f, -90f })
                    IconArc(t, Vector3.zero, 0.48f, a, a - 85f, 0.08f, 0.17f, RotateCol);
                break;
            }
            case CourseIcon.WallBreak:
            {
                // ハンマー（左上に頭、右下へ柄）＋ 当たったところの星
                IconPart(t, PrimitiveType.Cylinder, new Vector3(0.1f, -0.05f, 0f), new Vector3(0.1f, 0.5f, 0.1f),
                         new Color(0.6f, 0.4f, 0.2f), new Vector3(0f, 0f, -126.87f));
                IconPart(t, PrimitiveType.Cube, new Vector3(-0.3f, 0.25f, 0f), new Vector3(0.6f, 0.3f, 0.3f),
                         new Color(0.3f, 0.3f, 0.35f), new Vector3(0f, 0f, 53.13f));
                var star = new Color(1f, 0.85f, 0.1f);
                IconStar(t, new Vector3(-0.62f, -0.3f, 0f),  0.14f, star);
                IconStar(t, new Vector3(-0.2f,  -0.52f, 0f), 0.11f, star);
                break;
            }
        }
        return root;
    }

    // 目印用ライト（シーンに平行光源がなければ作る。向きは LateUpdate でプレイヤーに合わせる）
    void EnsureIconLight()
    {
        if (iconLight != null) return;
        foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { iconLight = l; return; }
        var go = new GameObject("IconLight");
        iconLight = go.AddComponent<Light>();
        iconLight.type = LightType.Directional;
        iconLight.intensity = 1.1f;
    }

    GameObject IconPart(Transform root, PrimitiveType type, Vector3 lpos, Vector3 lscale, Color col,
                        Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(type);
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root, false);
        go.transform.localPosition    = lpos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale       = lscale;
        SetLitColor(go, col);
        return go;
    }

    // 両面のメッシュ（裏面は頂点を分けて法線が打ち消し合わないように）
    GameObject IconMesh(Transform root, Vector3 lpos, Quaternion lrot, List<Vector3> v, List<int> tri, Color col)
    {
        int n = v.Count, m = tri.Count;
        for (int i = 0; i < n; i++) v.Add(v[i]);
        for (int i = 0; i < m; i += 3) { tri.Add(tri[i + 2] + n); tri.Add(tri[i + 1] + n); tri.Add(tri[i] + n); }
        var mesh = new Mesh { vertices = v.ToArray(), triangles = tri.ToArray() };
        mesh.RecalculateNormals();
        var go = new GameObject("IconMesh");
        go.transform.SetParent(root, false);
        go.transform.localPosition = lpos;
        go.transform.localRotation = lrot;
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>();
        SetLitColor(go, col);
        return go;
    }

    // 円すい（basePos から dir の向きに高さ h）
    void IconCone(Transform root, Vector3 basePos, Vector3 dir, float r, float h, Color col)
    {
        const int seg = 16;
        var v = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            var p0 = new Vector3(Mathf.Cos(a0) * r, 0f, Mathf.Sin(a0) * r);
            var p1 = new Vector3(Mathf.Cos(a1) * r, 0f, Mathf.Sin(a1) * r);
            int b = v.Count;
            v.Add(p0); v.Add(new Vector3(0f, h, 0f)); v.Add(p1);   // 側面
            v.Add(p0); v.Add(p1); v.Add(Vector3.zero);             // 底
            tri.AddRange(new[] { b, b + 1, b + 2, b + 3, b + 4, b + 5 });
        }
        var mesh = new Mesh { vertices = v.ToArray(), triangles = tri.ToArray() };
        mesh.RecalculateNormals();
        var go = new GameObject("IconCone");
        go.transform.SetParent(root, false);
        go.transform.localPosition = basePos;
        go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
        go.AddComponent<MeshFilter>().mesh = mesh;
        go.AddComponent<MeshRenderer>();
        SetLitColor(go, col);
    }

    // XY 平面の弧の矢印（角度は +X から反時計回り。deg1 < deg0 なら時計回りに進む）
    void IconArc(Transform root, Vector3 center, float radius, float deg0, float deg1, float thick, float head, Color col)
    {
        int n = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(deg1 - deg0) / 8f));
        float step = (deg1 - deg0) / n;
        float chord = 2f * radius * Mathf.Sin(Mathf.Abs(step) * 0.5f * Mathf.Deg2Rad) * 1.15f;
        for (int i = 0; i < n; i++)
        {
            float a = (deg0 + step * (i + 0.5f)) * Mathf.Deg2Rad;
            var p = center + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius;
            IconPart(root, PrimitiveType.Cube, p, new Vector3(chord, thick, thick), col,
                     new Vector3(0f, 0f, a * Mathf.Rad2Deg + 90f));
        }
        float e = deg1 * Mathf.Deg2Rad, sgn = Mathf.Sign(deg1 - deg0);
        var end = center + new Vector3(Mathf.Cos(e), Mathf.Sin(e), 0f) * radius;
        var tan = new Vector3(-Mathf.Sin(e), Mathf.Cos(e), 0f) * sgn;
        IconCone(root, end, tan, head * 0.75f, head, col);
    }

    // 輪のある星（球＋傾いた輪）
    void IconPlanet(Transform root, Vector3 c, float r, Color col)
    {
        IconPart(root, PrimitiveType.Sphere, c, Vector3.one * r * 2f, col);
        const int seg = 32;
        var v = new List<Vector3>(); var tri = new List<int>();
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v.Add(d * r * 1.25f); v.Add(d * r * 1.75f);
            int j = (i + 1) % seg;
            tri.AddRange(new[] { i * 2, j * 2 + 1, i * 2 + 1, i * 2, j * 2, j * 2 + 1 });
        }
        IconMesh(root, c, Quaternion.Euler(-15f, 0f, -20f), v, tri, new Color(1f, 0.9f, 0.55f));
    }

    // 小さな三角（dir=+1 で右向き ▶、-1 で左向き ◀）
    void IconTriangle(Transform root, Vector3 c, int dir, float s, Color col)
    {
        var v = new List<Vector3> { new Vector3(-s * dir, s, 0f), new Vector3(s * dir, 0f, 0f), new Vector3(-s * dir, -s, 0f) };
        IconMesh(root, c, Quaternion.identity, v, new List<int> { 0, 1, 2 }, col);
    }

    // 五角の星（平ら）
    void IconStar(Transform root, Vector3 c, float r, Color col)
    {
        var v = new List<Vector3> { Vector3.zero }; var tri = new List<int>();
        for (int i = 0; i < 10; i++)
        {
            float a = (90f + i * 36f) * Mathf.Deg2Rad, rr = i % 2 == 0 ? r : r * 0.45f;
            v.Add(new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, 0f));
        }
        for (int i = 0; i < 10; i++) tri.AddRange(new[] { 0, 1 + i, 1 + (i + 1) % 10 });
        IconMesh(root, c, Quaternion.identity, v, tri, col);
    }

    void SetLitColor(GameObject go, Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) { SetColor(go, color); return; }
        var mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.35f);
        go.GetComponent<Renderer>().material = mat;
    }

    // 空中に浮かぶ文字（1枚。プレイヤーのいる側だけに向く → LateUpdate）
    GameObject MakeLabel(Vector3 pos, string text)
    {
        var go = new GameObject("CourseLabel");
        go.transform.SetParent(transform);
        go.transform.position = pos;

        var tm = go.AddComponent<TextMesh>();
        tm.text          = text;
        tm.font          = builtinFont;
        tm.fontSize      = 64;
        tm.characterSize = cellSize * 0.025f;   // 1行が天井と左右の壁に収まる大きさ
        tm.anchor        = TextAnchor.MiddleCenter;
        tm.alignment     = TextAlignment.Center;
        tm.color         = Color.white;

        var mr = go.GetComponent<MeshRenderer>();
        if (mr != null && builtinFont != null) mr.sharedMaterial = LabelMaterial();
        return go;
    }

    // 文字の上に乗せる金の王冠（幅は全角2文字くらい）。label の子にするので一緒にプレイヤーの方を向く
    void MakeCrown(Transform label)
    {
        EnsureIconLight();
        float em = cellSize * 0.025f * 64f * 0.1f;   // MakeLabel の 1文字の大きさ（characterSize × fontSize / 10）
        float w = em * 1.8f, h = em * 1.1f, yb = -h * 0.1f;
        var root = new GameObject("Crown");
        root.transform.SetParent(label, false);
        root.transform.localPosition = new Vector3(0f, em * 0.55f + h * 0.5f, 0f);
        var gold = new Color(1f, 0.78f, 0.15f);

        // 外形（左下から反時計回り：帯の下辺 → 右の山 → 谷 → 真ん中の山 → 谷 → 左の山）を帯の中心から扇形に張る
        var v = new List<Vector3> {
            new Vector3(0f, -h * 0.3f, 0f),
            new Vector3(-w * 0.5f, -h * 0.5f, 0f), new Vector3( w * 0.5f, -h * 0.5f, 0f),
            new Vector3( w * 0.5f,  h * 0.5f, 0f), new Vector3( w * 0.25f, yb, 0f),
            new Vector3( 0f,        h * 0.5f, 0f), new Vector3(-w * 0.25f, yb, 0f),
            new Vector3(-w * 0.5f,  h * 0.5f, 0f),
        };
        var tri = new List<int>();
        for (int i = 1; i <= 7; i++) tri.AddRange(new[] { 0, i, i % 7 + 1 });
        IconMesh(root.transform, Vector3.zero, Quaternion.identity, v, tri, gold);

        // 山の先の玉
        foreach (float px in new[] { -w * 0.5f, 0f, w * 0.5f })
            IconPart(root.transform, PrimitiveType.Sphere, new Vector3(px, h * 0.5f, 0f), Vector3.one * em * 0.16f, gold);
    }

    // 壁や天井に隠れる文字の材質（Resources/Maze3DText.shader）。なければ標準のフォント材質
    Material labelMat;
    Material LabelMaterial()
    {
        if (labelMat != null) return labelMat;
        var sh = Shader.Find("Maze3D/TextDepth");
        if (sh == null) return builtinFont.material;
        labelMat = new Material(sh) { mainTexture = builtinFont.material.mainTexture };
        // 新しい文字が増えるとフォントの画像が作り直されるので付け替える
        Font.textureRebuilt += f => { if (labelMat != null && f == builtinFont) labelMat.mainTexture = f.material.mainTexture; };
        return labelMat;
    }

    // 宝箱の文字を、プレイヤーがいる側（東西南北のどれか）にだけ向ける
    void LateUpdate()
    {
        if (playerTf == null || courseLabels.Count == 0) return;
        Vector3 eye = playerTf.position;
        // 目印用ライトはプレイヤーの斜め後ろ上から当てる（正面が明るく見える）
        if (iconLight != null && iconLight.name == "IconLight")
            iconLight.transform.rotation = Quaternion.Euler(40f, playerTf.eulerAngles.y + 25f, 0f);
        foreach (var lb in courseLabels)
        {
            if (lb == null) continue;
            Vector3 d = lb.position - eye; d.y = 0f;
            bool onCell = d.sqrMagnitude < (cellSize * 0.3f) * (cellSize * 0.3f);
            lb.gameObject.SetActive(!onCell);   // 宝箱の真上にいるときは消す
            if (onCell) continue;

            float yaw = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? (d.x > 0f ? 90f : 270f)
                                                         : (d.z > 0f ? 0f  : 180f);
            lb.rotation = Quaternion.Euler(0f, yaw, 0f);
        }
    }

    void SetColor(GameObject go, Color color)
    {
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        else                               mat.color = color;
        go.GetComponent<Renderer>().material = mat;
    }
}
