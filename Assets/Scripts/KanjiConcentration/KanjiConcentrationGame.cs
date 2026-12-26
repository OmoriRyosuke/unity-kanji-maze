using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections;
using System.Collections.Generic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

public class KanjiConcentrationGame : MonoBehaviour
{
    // ══════════════════════════════════════════════
    //  定数
    // ══════════════════════════════════════════════
    static readonly string[] AllKanji =
        { "候","侯","蛞","蛄","侍","待","科","料","末","未","飇","飆" };

    const int  MaxBoard    = 24;   // 最大盤面枚数
    const int  PresetCount = 5;
    const float MatchDelay = 1.0f, AIThink = 0.6f, AIFlip = 0.5f, Refill = 0.35f;

    static readonly Color CB  = new Color(0.19f,0.49f,0.60f); // 裏
    static readonly Color CF  = new Color(0.95f,0.95f,0.95f); // 表
    static readonly Color CM  = new Color(0.70f,0.90f,0.70f); // マッチ
    static readonly Color CON = new Color(0.19f,0.49f,0.60f); // トグルON
    static readonly Color COFF= new Color(0.55f,0.55f,0.55f); // トグルOFF
    static readonly Color CBTN= new Color(0.28f,0.28f,0.48f,0.92f);
    static readonly Color CRED= new Color(0.65f,0.15f,0.15f,0.92f);
    static readonly Color CGRN= new Color(0.18f,0.48f,0.18f,0.92f);
    static readonly Color CBLU= new Color(0.18f,0.35f,0.60f,0.92f);

    enum Mode { TwoPlayer, RandomAI, OptimalAI }

    // ══════════════════════════════════════════════
    //  カードデータ
    // ══════════════════════════════════════════════
    class Card
    {
        public int index, pairId; public string kanji;
        public bool flipped, matched;
        public Image img; public Button btn; public Text lbl;
    }

    // ══════════════════════════════════════════════
    //  ゲーム状態
    // ══════════════════════════════════════════════
    Mode   gameMode;
    string[] activeKanji;
    int    jokerPairId = -1;  // -1 = ジョーカーなし
    int    cols, rows, total;
    Card[] cards; Card c1, c2;
    bool   locked; int turn; int[] score; int remaining; bool over;
    Queue<(int pid, string k)> deck;
    Dictionary<int,int> aiMemory = new Dictionary<int,int>();

    // ══════════════════════════════════════════════
    //  クリエイト設定
    // ══════════════════════════════════════════════
    bool[]       defaultSel    = new bool[12];
    bool[]       defaultHidden = new bool[12];
    List<string> customKanji  = new List<string>();
    List<bool>   customSel    = new List<bool>();
    bool         deleteModeActive  = false;
    bool         multiDeleteMode   = false;
    bool         jokerMode    = false;
    string       customInput = "";

    // ══════════════════════════════════════════════
    //  UI
    // ══════════════════════════════════════════════
    Font       font;
    GameObject uiRoot;
    Text       txtRemaining, txtTurn, txtResult, txtDeck;
    Text[]     txtScore;
    Image[]    defImgs;
    List<Image> customImgList = new List<Image>();
    Text       cntTxt;

    // ══════════════════════════════════════════════
    //  ユーティリティ
    // ══════════════════════════════════════════════
    static Vector2 V(float x, float y) => new Vector2(x, y);
    string PN(int i) => gameMode == Mode.TwoPlayer
        ? (i==0 ? "先攻" : "後攻") : (i==0 ? "プレイヤー" : "COM");
    bool IsAI => (gameMode==Mode.RandomAI||gameMode==Mode.OptimalAI) && turn==1;

    string[] GetActive()
    {
        var r = new List<string>();
        for (int i=0; i<AllKanji.Length; i++) if (!defaultHidden[i]&&defaultSel[i]) r.Add(AllKanji[i]);
        for (int i=0; i<customKanji.Count; i++) if (i<customSel.Count&&customSel[i]) r.Add(customKanji[i]);
        return r.ToArray();
    }

    // ══════════════════════════════════════════════
    //  Start
    // ══════════════════════════════════════════════
    void Start()
    {
        font = Font.CreateDynamicFontFromOSFont(
            new[]{"Meiryo","Yu Gothic UI","Yu Gothic","MS Gothic","Arial"}, 14);
        if (font==null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        EnsureES();
        if (AudioManager.Instance==null)
            new GameObject("AudioManager").AddComponent<AudioManager>();
        var cam = Camera.main;
        if (cam) { cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=Color.white; }
        for (int i=0; i<AllKanji.Length; i++) defaultSel[i]=true;
        ShowModeSelect();
    }

    // ══════════════════════════════════════════════
    //  モード選択
    // ══════════════════════════════════════════════
    void ShowModeSelect()
    {
        StopAllCoroutines();
        AudioManager.Instance?.PlayBGM("canon");
        var cam=Camera.main;
        if (cam) cam.backgroundColor=new Color(0.102f,0.129f,0.243f);
        Build("ModeSelect", root => {
            // 全画面暗背景 (#1a1a2e)
            var bg=new GameObject("BG"); bg.transform.SetParent(root,false);
            bg.AddComponent<Image>().color=new Color(0.102f,0.129f,0.243f);
            var bgRt=bg.GetComponent<RectTransform>();
            bgRt.anchorMin=Vector2.zero; bgRt.anchorMax=Vector2.one; bgRt.offsetMin=bgRt.offsetMax=Vector2.zero;
            // 上部グラデーション層 (#0f3460 at top)
            var bg2=new GameObject("BG2"); bg2.transform.SetParent(root,false);
            bg2.AddComponent<Image>().color=new Color(0.059f,0.204f,0.376f,0.45f);
            var bg2Rt=bg2.GetComponent<RectTransform>();
            bg2Rt.anchorMin=V(0f,0.6f); bg2Rt.anchorMax=Vector2.one; bg2Rt.offsetMin=bg2Rt.offsetMax=Vector2.zero;
            // タイトル (#e8e0ff)
            var titleT=MkTxt(root,"漢字　神経衰弱",V(0.08f,0.78f),V(0.92f,0.92f),40,Color.white);
            titleT.alignment=TextAnchor.MiddleCenter;
            titleT.resizeTextForBestFit=true;
            titleT.resizeTextMinSize=16;
            titleT.resizeTextMaxSize=52;
            // メニュー項目
            MkMenuItem(root,"２人モード","対戦プレイ","対",
                new Color(0.655f,0.545f,0.980f),
                ()=>BeginGame(AllKanji,Mode.TwoPlayer,false),V(0.08f,0.63f),V(0.92f,0.77f));
            MkMenuItem(root,"ランダムモード","1人 vs ランダムCOM","乱",
                new Color(0.220f,0.741f,0.973f),
                ()=>BeginGame(AllKanji,Mode.RandomAI,false),V(0.08f,0.48f),V(0.92f,0.62f));
            MkMenuItem(root,"最適モード","1人 vs 記憶型COM","脳",
                new Color(0.204f,0.827f,0.600f),
                ()=>BeginGame(AllKanji,Mode.OptimalAI,false),V(0.08f,0.33f),V(0.92f,0.47f));
            MkMenuItem(root,"クリエイトモード","漢字を選ぶ","創",
                new Color(0.961f,0.620f,0.043f),
                ShowKanjiSelect,V(0.08f,0.18f),V(0.92f,0.32f));
            // ⚙ 設定ボタン（右上）
            MkBtnC(root,"⚙",ShowSettings,V(0.88f,0.90f),V(0.98f,0.98f),
                new Color(0.3f,0.3f,0.5f,0.8f));
        });
    }

    // ══════════════════════════════════════════════
    //  クリエイト：漢字選択
    // ══════════════════════════════════════════════
    void ShowKanjiSelect()
    {
        defImgs = new Image[AllKanji.Length];
        customImgList.Clear();
        var cam2=Camera.main;
        if (cam2) cam2.backgroundColor=new Color(0.102f,0.129f,0.243f);
        Build("KanjiSelect", root => {
            // 全画面暗背景
            var bg=new GameObject("BG"); bg.transform.SetParent(root,false);
            bg.AddComponent<Image>().color=new Color(0.102f,0.129f,0.243f);
            var bgRt=bg.GetComponent<RectTransform>();
            bgRt.anchorMin=Vector2.zero; bgRt.anchorMax=Vector2.one; bgRt.offsetMin=bgRt.offsetMax=Vector2.zero;

            // タイトル
            MkTxt(root,"漢字神経衰弱",V(0.02f,0.94f),V(0.98f,0.99f),32,new Color(0.91f,0.88f,1.0f))
                .alignment = TextAnchor.MiddleCenter;
            MkTxt(root,"漢字を選んでください",V(0.02f,0.91f),V(0.98f,0.94f),16,new Color(0.75f,0.72f,0.90f))
                .alignment = TextAnchor.MiddleCenter;

            // ── 統合漢字グリッド（デフォルト4列固定, カスタムは右に列追加）y=0.43-0.91
            int extraCols=customKanji.Count==0?0:Mathf.CeilToInt((float)customKanji.Count/3);
            int gridCols=4+extraCols;
            const float gx0=0.02f,gx1=0.98f,gy_top=0.91f;
            float rowH=0.48f/3f, cw=(gx1-gx0)/gridCols;
            const float dp=0.007f;

            // デフォルト漢字（削除されたものは左詰め）
            int visIdx=0;
            for (int i=0; i<AllKanji.Length; i++)
            {
                if (defaultHidden[i]) continue;
                int ii=i, col=visIdx%4, row=visIdx/4;
                visIdx++;
                float ax=gx0+col*cw+dp, bx=gx0+(col+1)*cw-dp;
                float ay=gy_top-(row+1)*rowH+dp, by=gy_top-row*rowH-dp;
                var go=new GameObject($"D{i}"); go.transform.SetParent(root,false);
                var img=go.AddComponent<Image>(); img.color=defaultSel[i]?CON:COFF;
                var btn=go.AddComponent<Button>(); btn.onClick.AddListener(()=>ToggleDef(ii));
                var rt=go.GetComponent<RectTransform>();
                rt.anchorMin=V(ax,ay); rt.anchorMax=V(bx,by); rt.offsetMin=rt.offsetMax=Vector2.zero;
                var lgo=new GameObject("L"); lgo.transform.SetParent(go.transform,false);
                var lt=lgo.AddComponent<Text>();
                lt.font=font; lt.text=AllKanji[i]; lt.color=Color.white;
                lt.alignment=TextAnchor.MiddleCenter;
                lt.resizeTextForBestFit=true; lt.resizeTextMinSize=12; lt.resizeTextMaxSize=38;
                lt.raycastTarget=false;
                var lrt=lgo.GetComponent<RectTransform>();
                lrt.anchorMin=Vector2.zero; lrt.anchorMax=Vector2.one; lrt.offsetMin=lrt.offsetMax=Vector2.zero;
                defImgs[i]=img;
            }

            // カスタム漢字タイル（列4以降, 3行ずつ, クリックでトグル）
            for (int i=0; i<customKanji.Count; i++)
            {
                int ii=i;
                int col=4+(i/3), row=i%3;
                float ax=gx0+col*cw+dp, bx=gx0+(col+1)*cw-dp;
                float ay=gy_top-(row+1)*rowH+dp, by=gy_top-row*rowH-dp;
                var go=new GameObject($"CK{i}"); go.transform.SetParent(root,false);
                bool sel=ii<customSel.Count&&customSel[ii];
                var img=go.AddComponent<Image>(); img.color=sel?CON:COFF;
                customImgList.Add(img);
                var btn=go.AddComponent<Button>(); btn.onClick.AddListener(()=>ToggleCustom(ii));
                var rt=go.GetComponent<RectTransform>();
                rt.anchorMin=V(ax,ay); rt.anchorMax=V(bx,by); rt.offsetMin=rt.offsetMax=Vector2.zero;
                var lgo=new GameObject("L"); lgo.transform.SetParent(go.transform,false);
                var lt=lgo.AddComponent<Text>();
                lt.font=font; lt.text=customKanji[i]; lt.color=Color.white;
                lt.alignment=TextAnchor.MiddleCenter;
                lt.resizeTextForBestFit=true; lt.resizeTextMinSize=12; lt.resizeTextMaxSize=38;
                lt.raycastTarget=false;
                var lrt=lgo.GetComponent<RectTransform>();
                lrt.anchorMin=Vector2.zero; lrt.anchorMax=Vector2.one; lrt.offsetMin=lrt.offsetMax=Vector2.zero;
            }

            // ── 1行: [カスタム追加:][InputField][追加][全選択][全解除][削除]  y=0.35-0.41
            MkTxt(root,"カスタム追加:",V(0.02f,0.35f),V(0.14f,0.41f),11,Color.white).alignment=TextAnchor.MiddleLeft;
            // ボーダー（root直下）
            var ifBdr=new GameObject("IFB"); ifBdr.transform.SetParent(root,false);
            ifBdr.AddComponent<Image>().color=new Color(0.28f,0.32f,0.52f);
            var ifBdrRt=ifBdr.GetComponent<RectTransform>();
            ifBdrRt.anchorMin=V(0.15f,0.35f); ifBdrRt.anchorMax=V(0.33f,0.41f);
            ifBdrRt.offsetMin=ifBdrRt.offsetMax=Vector2.zero;
            // InputField（root直下, ボーダーの2px内側）
            var ifGo=new GameObject("IF"); ifGo.transform.SetParent(root,false);
            var ifImg=ifGo.AddComponent<Image>(); ifImg.color=Color.white;
            var ifRt=ifGo.GetComponent<RectTransform>();
            ifRt.anchorMin=V(0.15f,0.35f); ifRt.anchorMax=V(0.33f,0.41f);
            ifRt.offsetMin=new Vector2(2,2); ifRt.offsetMax=new Vector2(-2,-2);

            var tGo=new GameObject("T"); tGo.transform.SetParent(ifGo.transform,false);
            var tComp=tGo.AddComponent<Text>();
            tComp.font=font; tComp.fontSize=18; tComp.color=Color.black;
            tComp.alignment=TextAnchor.MiddleLeft;
            tComp.horizontalOverflow=HorizontalWrapMode.Overflow;
            tComp.verticalOverflow=VerticalWrapMode.Overflow;
            var tRt=tGo.GetComponent<RectTransform>();
            tRt.anchorMin=Vector2.zero; tRt.anchorMax=Vector2.one;
            tRt.offsetMin=new Vector2(5,0); tRt.offsetMax=new Vector2(-3,0);

            var phGo=new GameObject("Ph"); phGo.transform.SetParent(ifGo.transform,false);
            var phComp=phGo.AddComponent<Text>();
            phComp.font=font; phComp.fontSize=14; phComp.color=new Color(0.65f,0.65f,0.72f);
            phComp.text="漢字を入力"; phComp.alignment=TextAnchor.MiddleLeft;
            var phRt=phGo.GetComponent<RectTransform>();
            phRt.anchorMin=Vector2.zero; phRt.anchorMax=Vector2.one;
            phRt.offsetMin=new Vector2(5,0); phRt.offsetMax=new Vector2(-3,0);

            var iField=ifGo.AddComponent<InputField>();
            iField.targetGraphic=ifImg;
            iField.textComponent=tComp; iField.placeholder=phComp;
            iField.characterLimit=4; iField.text=customInput;
            iField.caretColor=new Color(0.1f,0.1f,0.6f); iField.caretWidth=2;
            iField.customCaretColor=true;
            iField.onValueChanged.AddListener(v=>customInput=v);
            iField.onEndEdit.AddListener(v=>{
#if ENABLE_INPUT_SYSTEM
                if (UnityEngine.InputSystem.Keyboard.current?.enterKey.wasPressedThisFrame==true||
                    UnityEngine.InputSystem.Keyboard.current?.numpadEnterKey.wasPressedThisFrame==true)
                    AddCustom();
#else
                if (Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter))
                    AddCustom();
#endif
            });

            MkBtn(root,"追加",     AddCustom,              V(0.34f,0.35f),V(0.44f,0.41f));
            MkBtn(root,"全選択",   ()=>SetAllDef(true),   V(0.45f,0.35f),V(0.56f,0.41f));
            MkBtn(root,"全解除",   ()=>SetAllDef(false),  V(0.57f,0.35f),V(0.68f,0.41f));
            MkBtnC(root,"削除",    ToggleDeleteMode,      V(0.69f,0.35f),V(0.79f,0.41f),
                (deleteModeActive&&!multiDeleteMode)?CRED:new Color(0.45f,0.20f,0.20f,0.92f));
            MkBtnC(root,"複数削除",ToggleMultiDelete,     V(0.80f,0.35f),V(0.98f,0.41f),
                multiDeleteMode?CRED:new Color(0.45f,0.20f,0.20f,0.92f));

            // ── ジョーカーモード + 件数  y=0.27-0.33
            MkBtnC(root, jokerMode?"ジョーカー：ON":"ジョーカー：OFF",
                ToggleJoker, V(0.02f,0.27f),V(0.38f,0.33f),
                jokerMode ? CRED : new Color(0.4f,0.4f,0.4f,0.92f));
            cntTxt=MkTxt(root,CntTxt(),V(0.40f,0.27f),V(0.98f,0.33f),15,Color.white);
            cntTxt.alignment=TextAnchor.MiddleLeft;

            // ── プリセット（小さめ）  保存:y=0.19-0.25  読込:y=0.11-0.17
            MkTxt(root,"保存:",V(0.02f,0.19f),V(0.12f,0.25f),13,Color.white);
            for (int i=0; i<PresetCount; i++)
            {
                int ii=i; bool has=PlayerPrefs.HasKey($"P{i}d");
                MkBtnC(root,has?$"[{i+1}]":$"({i+1})",()=>SavePreset(ii),
                    V(0.13f+i*0.17f,0.19f),V(0.13f+i*0.17f+0.15f,0.25f),
                    has?CGRN:new Color(0.4f,0.4f,0.4f,0.92f));
            }
            MkTxt(root,"読込:",V(0.02f,0.11f),V(0.12f,0.17f),13,Color.white);
            for (int i=0; i<PresetCount; i++)
            {
                int ii=i; bool has=PlayerPrefs.HasKey($"P{i}d");
                MkBtnC(root,has?$"[{i+1}]":"---",()=>LoadPreset(ii),
                    V(0.13f+i*0.17f,0.11f),V(0.13f+i*0.17f+0.15f,0.17f),
                    has?CBLU:new Color(0.4f,0.4f,0.4f,0.92f));
            }

            // ── 下部ナビ一行: [◀戻る][２人で遊ぶ][ランダムCOMと][最適COMと]  y=0.01-0.09
            MkBtn(root,"◀ 戻る",      ShowModeSelect,              V(0.02f,0.01f),V(0.14f,0.09f));
            MkBtn(root,"２人で遊ぶ",   ()=>StartCreate(Mode.TwoPlayer), V(0.16f,0.01f),V(0.40f,0.09f));
            MkBtn(root,"ランダムCOMと",()=>StartCreate(Mode.RandomAI),  V(0.42f,0.01f),V(0.68f,0.09f));
            MkBtn(root,"最適COMと",    ()=>StartCreate(Mode.OptimalAI), V(0.70f,0.01f),V(0.98f,0.09f));
        });
    }

    // ── クリエイト操作
    void ToggleDef(int i)
    {
        if (deleteModeActive) {
            defaultHidden[i]=true; defaultSel[i]=false;
            if (!multiDeleteMode) deleteModeActive=false;
            ShowKanjiSelect(); return;
        }
        defaultSel[i]=!defaultSel[i];
        defImgs[i].color=defaultSel[i]?CON:COFF;
        if (cntTxt) cntTxt.text=CntTxt();
    }
    void SetAllDef(bool v)
    {
        for (int i=0;i<AllKanji.Length;i++) { defaultSel[i]=v; if(v) defaultHidden[i]=false; }
        for (int i=0;i<customKanji.Count;i++) customSel[i]=v;
        ShowKanjiSelect();
    }
    void ToggleCustom(int i)
    {
        if (deleteModeActive) {
            if (!multiDeleteMode) deleteModeActive=false;
            RemoveCustom(i); return;
        }
        if (i>=customSel.Count) return;
        customSel[i]=!customSel[i];
        if (i<customImgList.Count) customImgList[i].color=customSel[i]?CON:COFF;
        if (cntTxt) cntTxt.text=CntTxt();
    }
    void ToggleDeleteMode()
    {
        multiDeleteMode=false;
        deleteModeActive=!deleteModeActive;
        ShowKanjiSelect();
    }
    void ToggleMultiDelete()
    {
        multiDeleteMode=!multiDeleteMode;
        deleteModeActive=multiDeleteMode;
        ShowKanjiSelect();
    }
    void AddCustom()
    {
        string s=customInput.Trim();
        if (s.Length==0||customKanji.Contains(s)) return;
        customKanji.Add(s); customSel.Add(true); customInput=""; ShowKanjiSelect();
    }
    void RemoveCustom(int i)
    {
        if (i<customKanji.Count) { customKanji.RemoveAt(i); customSel.RemoveAt(i); ShowKanjiSelect(); }
    }
    void ToggleJoker() { jokerMode=!jokerMode; ShowKanjiSelect(); }
    string CntTxt()
    {
        int n=GetActive().Length;
        int cards=jokerMode?n*2-1:n*2;
        return jokerMode
            ? $"{n}種選択中　{cards}枚（うち1枚がジョーカー）"
            : $"{n}種選択中　{cards}枚";
    }

    // ── プリセット保存/読込
    void SavePreset(int s)
    {
        string ds=""; for(int i=0;i<12;i++) ds+=defaultSel[i]?"1":"0";
        PlayerPrefs.SetString($"P{s}d",ds);
        PlayerPrefs.SetString($"P{s}c",string.Join(",",customKanji));
        PlayerPrefs.SetInt($"P{s}j",jokerMode?1:0);
        PlayerPrefs.Save(); ShowKanjiSelect();
    }
    void LoadPreset(int s)
    {
        if (!PlayerPrefs.HasKey($"P{s}d")) return;
        string ds=PlayerPrefs.GetString($"P{s}d","");
        for (int i=0;i<12&&i<ds.Length;i++) defaultSel[i]=(ds[i]=='1');
        string cs=PlayerPrefs.GetString($"P{s}c","");
        customKanji=cs.Length==0?new List<string>():new List<string>(cs.Split(','));
        customSel.Clear(); for(int i=0;i<customKanji.Count;i++) customSel.Add(true);
        jokerMode=PlayerPrefs.GetInt($"P{s}j",0)==1;
        ShowKanjiSelect();
    }

    // ── クリエイト開始
    void StartCreate(Mode mode)
    {
        var k=GetActive();
        if (k.Length==0) return;
        if (jokerMode&&k.Length<2) return;
        BeginGame(k,mode,jokerMode);
    }

    // ══════════════════════════════════════════════
    //  ゲーム開始
    // ══════════════════════════════════════════════
    void BeginGame(string[] kanji, Mode mode, bool withJoker)
    {
        gameMode=mode; activeKanji=kanji;
        jokerPairId=withJoker?Random.Range(0,kanji.Length):-1;
        NewGame();
    }

    void NewGame()
    {
        StopAllCoroutines();
        int n=activeKanji.Length;

        // 個別カードエントリ（ジョーカーは1枚のみ）
        var all=new List<(int pid,string k)>();
        for (int i=0;i<n;i++)
        {
            all.Add((i,activeKanji[i]));
            if (i!=jokerPairId) all.Add((i,activeKanji[i]));
        }
        Shuffle(all);

        bool useDeck=all.Count>MaxBoard;
        int bc=useDeck?MaxBoard:all.Count;
        var board=all.GetRange(0,bc);

        deck=null;
        if (useDeck)
            deck=new Queue<(int,string)>(all.GetRange(bc,all.Count-bc));

        total=bc;
        cols=useDeck?6:(total<=4?2:total<=8?4:6);
        rows=useDeck?4:Mathf.CeilToInt((float)total/cols);

        cards=new Card[total];
        for (int i=0;i<total;i++)
            cards[i]=new Card{index=i,pairId=board[i].pid,kanji=board[i].k};

        score=new int[2]; turn=(gameMode!=Mode.TwoPlayer)?Random.Range(0,2):0;
        remaining=jokerPairId>=0?n-1:n;
        c1=c2=null; locked=false; over=false;
        aiMemory.Clear();
        BuildGameUI();
        if (IsAI) StartCoroutine(AITurn());
    }

    static void Shuffle<T>(List<T> list)
    {
        for (int i=list.Count-1;i>0;i--)
        { int j=Random.Range(0,i+1); T t=list[i];list[i]=list[j];list[j]=t; }
    }

    // ══════════════════════════════════════════════
    //  ゲームUI構築
    // ══════════════════════════════════════════════
    void BuildGameUI()
    {
        AudioManager.Instance?.PlayBGM("lastboss");
        var cam=Camera.main;
        if (cam) cam.backgroundColor=Color.white;
        Build("KanjiUI", root => {
            MkTxt(root,"漢字神経衰弱",V(0.01f,0.94f),V(0.22f,1.00f),16,new Color(0.40f,0.30f,0.65f))
                .alignment=TextAnchor.MiddleLeft;
            txtRemaining=MkTxt(root,$"残り　{remaining}　組",V(0.01f,0.87f),V(0.22f,0.94f),20,Color.black);
            txtDeck=MkTxt(root,DeckTxt(),V(0.01f,0.83f),V(0.22f,0.89f),14,new Color(0.4f,0.4f,0.4f));
            txtScore=new Text[2];
            txtScore[0]=MkTxt(root,$"{PN(0)}　0枚",V(0.01f,0.76f),V(0.22f,0.83f),17,Color.black);
            txtScore[1]=MkTxt(root,$"{PN(1)}　0枚",V(0.01f,0.69f),V(0.22f,0.76f),17,Color.black);
            txtTurn=MkTxt(root,$"▶ {PN(turn)} のターン",V(0.01f,0.60f),V(0.22f,0.69f),15,new Color(0.1f,0.3f,0.7f));
            if (jokerPairId>=0)
                MkTxt(root,"ジョーカーあり",V(0.01f,0.55f),V(0.22f,0.60f),13,new Color(0.7f,0.2f,0.2f));
            txtResult=MkTxt(root,"",V(0.01f,0.40f),V(0.22f,0.55f),20,new Color(0.7f,0.1f,0.1f));
            MkTxt(root,"漢字",   V(0.01f,0.17f),V(0.22f,0.34f),42,new Color(0.12f,0.12f,0.12f));
            MkTxt(root,"神経衰弱",V(0.01f,0.06f),V(0.22f,0.19f),28,new Color(0.12f,0.12f,0.12f));
            MkBtn(root,"もう一度",NewGame,       V(0.01f,0.01f),V(0.12f,0.08f));
            MkBtn(root,"◀ 戻る",ShowModeSelect, V(0.13f,0.01f),V(0.22f,0.08f));

            const float x0=0.24f,x1=0.99f,y0=0.02f,y1=0.98f,pad=0.006f;
            float cw=(x1-x0)/cols, ch=(y1-y0)/rows;
            for (int i=0;i<total;i++)
            {
                int col=i%cols, row=i/cols;
                MakeCardUI(root,i,
                    x0+col*cw+pad, y1-(row+1)*ch+pad,
                    x0+(col+1)*cw-pad, y1-row*ch-pad);
            }
        });
    }

    void MakeCardUI(Transform parent,int idx,float ax,float ay,float bx,float by)
    {
        var cd=cards[idx];
        var go=new GameObject($"C{idx}"); go.transform.SetParent(parent,false);
        var img=go.AddComponent<Image>(); img.color=CB;
        var btn=go.AddComponent<Button>();
        var cb=btn.colors;
        cb.highlightedColor=new Color(0.26f,0.58f,0.70f);
        cb.pressedColor    =new Color(0.14f,0.41f,0.52f);
        btn.colors=cb;
        var rt=go.GetComponent<RectTransform>();
        rt.anchorMin=V(ax,ay); rt.anchorMax=V(bx,by); rt.offsetMin=rt.offsetMax=Vector2.zero;

        var lgo=new GameObject("L"); lgo.transform.SetParent(go.transform,false);
        var lbl=lgo.AddComponent<Text>();
        lbl.font=font; lbl.text=cd.kanji; lbl.color=new Color(0.1f,0.1f,0.1f);
        lbl.alignment=TextAnchor.MiddleCenter;
        lbl.resizeTextForBestFit=true; lbl.resizeTextMinSize=10; lbl.resizeTextMaxSize=42;
        lbl.raycastTarget=false;
        lgo.SetActive(false);
        var lrt=lgo.GetComponent<RectTransform>();
        lrt.anchorMin=Vector2.zero; lrt.anchorMax=Vector2.one;
        lrt.offsetMin=new Vector2(4,4); lrt.offsetMax=new Vector2(-4,-4);

        cd.img=img; cd.btn=btn; cd.lbl=lbl;
        int n=idx; btn.onClick.AddListener(()=>OnClick(n));
    }

    // ══════════════════════════════════════════════
    //  クリック
    // ══════════════════════════════════════════════
    void OnClick(int idx)
    {
        if (locked||over||IsAI) return;
        var cd=cards[idx];
        if (cd.flipped||cd.matched) return;
        FlipUp(idx);
        if (c1==null) c1=cd;
        else { c2=cd; locked=true; StartCoroutine(Eval()); }
    }

    void FlipUp(int idx)
    {
        var cd=cards[idx];
        cd.flipped=true; cd.img.color=CF; cd.lbl.gameObject.SetActive(true);
        if (gameMode!=Mode.TwoPlayer) aiMemory[idx]=cd.pairId;
    }
    void FlipDn(Card cd)
    {
        cd.flipped=false; cd.img.color=CB; cd.lbl.gameObject.SetActive(false);
    }

    // ══════════════════════════════════════════════
    //  ペア判定
    // ══════════════════════════════════════════════
    IEnumerator Eval()
    {
        yield return new WaitForSeconds(MatchDelay);

        if (c1.pairId==c2.pairId)
        {
            // マッチ
            c1.matched=c2.matched=true;
            c1.img.color=c2.img.color=CM;
            c1.btn.interactable=c2.btn.interactable=false;
            score[turn]++; remaining--;
            int i1=c1.index, i2=c2.index;
            aiMemory.Remove(i1); aiMemory.Remove(i2);
            RefUI();

            if (remaining==0) { c1=c2=null; EndGame(); yield break; }

            // 山札補充（個別2枚をランダムに）
            if (deck!=null)
            {
                yield return new WaitForSeconds(Refill);
                if (deck.Count>=2)
                {
                    var(p1,k1)=deck.Dequeue(); var(p2,k2)=deck.Dequeue();
                    FillSlot(i1,p1,k1); FillSlot(i2,p2,k2);
                }
                else if (deck.Count==1)
                {
                    var(p1,k1)=deck.Dequeue();
                    FillSlot(i1,p1,k1);
                    cards[i2].btn.gameObject.SetActive(false);
                }
                else
                {
                    cards[i1].btn.gameObject.SetActive(false);
                    cards[i2].btn.gameObject.SetActive(false);
                }
                RefUI();
            }

            c1=c2=null; locked=false;
            if (IsAI) StartCoroutine(AITurn());
        }
        else
        {
            // ミスマッチ
            FlipDn(c1); FlipDn(c2);
            c1=c2=null; turn=(turn+1)%2; locked=false;
            RefUI();
            if (IsAI) StartCoroutine(AITurn());
        }
    }

    void FillSlot(int idx, int pid, string k)
    {
        var cd=cards[idx];
        cd.pairId=pid; cd.kanji=k; cd.flipped=false; cd.matched=false;
        cd.img.color=CB; cd.lbl.text=k; cd.lbl.gameObject.SetActive(false);
        cd.btn.interactable=true; cd.btn.gameObject.SetActive(true);
    }

    // ══════════════════════════════════════════════
    //  AI ターン
    // ══════════════════════════════════════════════
    IEnumerator AITurn()
    {
        yield return new WaitForSeconds(AIThink);
        if (gameMode==Mode.RandomAI) yield return AIRand();
        else yield return AIOpt();
    }

    IEnumerator AIRand()
    {
        int a=Pick(-1,false); FlipUp(a); c1=cards[a];
        yield return new WaitForSeconds(AIFlip);
        int b=Pick(a,false); FlipUp(b); c2=cards[b];
        locked=true; yield return StartCoroutine(Eval());
    }

    IEnumerator AIOpt()
    {
        // 既知ペアを探す（ジョーカーのpairIdは除外）
        int ka=-1, kb=-1;
        foreach (var a in aiMemory)
        {
            if (cards[a.Key].matched||cards[a.Key].flipped||a.Value==jokerPairId) continue;
            foreach (var b in aiMemory)
            {
                if (b.Key==a.Key||cards[b.Key].matched||cards[b.Key].flipped) continue;
                if (b.Value==a.Value) { ka=a.Key; kb=b.Key; break; }
            }
            if (ka!=-1) break;
        }

        if (ka!=-1)
        {
            FlipUp(ka); c1=cards[ka];
            yield return new WaitForSeconds(AIFlip);
            FlipUp(kb); c2=cards[kb];
        }
        else
        {
            int a=Pick(-1,true); if(a==-1) a=Pick(-1,false);
            FlipUp(a); c1=cards[a];
            yield return new WaitForSeconds(AIFlip);

            int pid=cards[a].pairId, b=-1;
            if (pid!=jokerPairId)
            {
                foreach (var kv in aiMemory)
                {
                    if (kv.Key==a||cards[kv.Key].matched||cards[kv.Key].flipped) continue;
                    if (kv.Value==pid) { b=kv.Key; break; }
                }
            }
            if (b==-1) b=Pick(a,true);
            if (b==-1) b=Pick(a,false);
            FlipUp(b); c2=cards[b];
        }
        locked=true; yield return StartCoroutine(Eval());
    }

    // unknownOnly=true: AI未記憶のカードのみ対象
    int Pick(int ex, bool unknownOnly)
    {
        var o=new List<int>();
        for (int i=0;i<total;i++)
        {
            if (cards[i].flipped||cards[i].matched||!cards[i].btn.gameObject.activeSelf||i==ex) continue;
            if (unknownOnly&&aiMemory.ContainsKey(i)) continue;
            o.Add(i);
        }
        return o.Count==0?-1:o[Random.Range(0,o.Count)];
    }

    // ══════════════════════════════════════════════
    //  UI 更新
    // ══════════════════════════════════════════════
    void RefUI()
    {
        txtRemaining.text=$"残り　{remaining}　組";
        txtDeck.text=DeckTxt();
        txtScore[0].text=$"{PN(0)}　{score[0]}枚";
        txtScore[1].text=$"{PN(1)}　{score[1]}枚";
        txtTurn.text=over?"":$"▶ {PN(turn)} のターン";
    }
    string DeckTxt() => deck==null||deck.Count==0?"":$"山札　{deck.Count}　枚";

    void EndGame()
    {
        over=true; txtTurn.text="";
        if (score[0]==score[1]) { txtResult.text="引き分け！"; return; }
        int w=score[0]>score[1]?0:1;
        txtResult.text=$"{PN(w)}\nの勝ち！";
        AudioManager.Instance?.PlaySE("kansei");
    }

    // ══════════════════════════════════════════════
    //  設定画面
    // ══════════════════════════════════════════════
    void ShowSettings()
    {
        var am = AudioManager.Instance;
        if (am==null) return;

        var ovGo = new GameObject("SettingsOverlay");
        var cv = ovGo.AddComponent<Canvas>();
        cv.renderMode = RenderMode.ScreenSpaceOverlay;
        cv.sortingOrder = 200;
        ovGo.AddComponent<CanvasScaler>();
        ovGo.AddComponent<GraphicRaycaster>();
        var ovT = ovGo.transform;

        // 半透明の暗幕（タップで閉じる）
        var dim = new GameObject("Dim"); dim.transform.SetParent(ovT,false);
        dim.AddComponent<Image>().color = new Color(0,0,0,0.55f);
        var dimRt = dim.GetComponent<RectTransform>();
        dimRt.anchorMin=Vector2.zero; dimRt.anchorMax=Vector2.one; dimRt.offsetMin=dimRt.offsetMax=Vector2.zero;
        var dimBtn = dim.AddComponent<Button>(); dimBtn.onClick.AddListener(()=>Destroy(ovGo));

        // パネル本体
        var panel = new GameObject("Panel"); panel.transform.SetParent(ovT,false);
        panel.AddComponent<Image>().color = new Color(0.11f,0.14f,0.24f,0.97f);
        var pRt = panel.GetComponent<RectTransform>();
        pRt.anchorMin=V(0.08f,0.28f); pRt.anchorMax=V(0.92f,0.72f);
        pRt.offsetMin=pRt.offsetMax=Vector2.zero;
        var pT = panel.transform;

        // タイトル
        MkTxt(pT,"設定",V(0f,0.80f),V(1f,1f),22,new Color(0.91f,0.88f,1f))
            .alignment=TextAnchor.MiddleCenter;

        // ── BGM音量 ──
        MkTxt(pT,"BGM音量",V(0.05f,0.57f),V(0.42f,0.73f),16,Color.white)
            .alignment=TextAnchor.MiddleLeft;
        var bgmLbl=MkTxt(pT,$"{Mathf.RoundToInt(am.BGMVolume*10)}",V(0.42f,0.57f),V(0.60f,0.73f),18,Color.white);
        bgmLbl.alignment=TextAnchor.MiddleCenter;
        MkBtnC(pT,"－",()=>{am.SetBGMVolume(am.BGMVolume-0.1f); bgmLbl.text=$"{Mathf.RoundToInt(am.BGMVolume*10)}";},
            V(0.60f,0.57f),V(0.76f,0.73f),CBTN);
        MkBtnC(pT,"＋",()=>{am.SetBGMVolume(am.BGMVolume+0.1f); bgmLbl.text=$"{Mathf.RoundToInt(am.BGMVolume*10)}";},
            V(0.78f,0.57f),V(0.95f,0.73f),CBTN);

        // ── SE音量 ──
        MkTxt(pT,"SE 音量",V(0.05f,0.35f),V(0.42f,0.51f),16,Color.white)
            .alignment=TextAnchor.MiddleLeft;
        var seLbl=MkTxt(pT,$"{Mathf.RoundToInt(am.SEVolume*10)}",V(0.42f,0.35f),V(0.60f,0.51f),18,Color.white);
        seLbl.alignment=TextAnchor.MiddleCenter;
        MkBtnC(pT,"－",()=>{am.SetSEVolume(am.SEVolume-0.1f); seLbl.text=$"{Mathf.RoundToInt(am.SEVolume*10)}";},
            V(0.60f,0.35f),V(0.76f,0.51f),CBTN);
        MkBtnC(pT,"＋",()=>{am.SetSEVolume(am.SEVolume+0.1f); seLbl.text=$"{Mathf.RoundToInt(am.SEVolume*10)}";},
            V(0.78f,0.35f),V(0.95f,0.51f),CBTN);

        // 閉じるボタン
        MkBtnC(pT,"閉じる",()=>Destroy(ovGo),V(0.2f,0.05f),V(0.8f,0.22f),CBTN);
    }

    // ══════════════════════════════════════════════
    //  UI ヘルパー
    // ══════════════════════════════════════════════
    void Build(string name, System.Action<Transform> f)
    {
        if (uiRoot) Destroy(uiRoot);
        uiRoot=new GameObject(name);
        var cv=uiRoot.AddComponent<Canvas>(); cv.renderMode=RenderMode.ScreenSpaceOverlay;
        uiRoot.AddComponent<CanvasScaler>(); uiRoot.AddComponent<GraphicRaycaster>();
        f(uiRoot.transform);
    }

    Text MkTxt(Transform p, string txt, Vector2 a, Vector2 b, int fs, Color c)
    {
        var go=new GameObject("T"); go.transform.SetParent(p,false);
        var t=go.AddComponent<Text>();
        t.font=font; t.text=txt; t.fontSize=fs; t.color=c; t.alignment=TextAnchor.UpperLeft;
        var rt=go.GetComponent<RectTransform>();
        rt.anchorMin=a; rt.anchorMax=b; rt.offsetMin=rt.offsetMax=Vector2.zero;
        return t;
    }

    void MkBtn(Transform p, string lbl, System.Action act, Vector2 a, Vector2 b)
        => MkBtnC(p,lbl,act,a,b,CBTN);

    void MkBtnC(Transform p, string lbl, System.Action act, Vector2 a, Vector2 b, Color col)
    {
        var go=new GameObject("B"); go.transform.SetParent(p,false);
        go.AddComponent<Image>().color=col;
        var btn=go.AddComponent<Button>(); btn.onClick.AddListener(()=>act());
        var rt=go.GetComponent<RectTransform>();
        rt.anchorMin=a; rt.anchorMax=b; rt.offsetMin=rt.offsetMax=Vector2.zero;
        var lgo=new GameObject("L"); lgo.transform.SetParent(go.transform,false);
        var lt=lgo.AddComponent<Text>();
        lt.font=font; lt.text=lbl; lt.color=Color.white;
        lt.alignment=TextAnchor.MiddleCenter; lt.raycastTarget=false;
        lt.resizeTextForBestFit=true; lt.resizeTextMinSize=9; lt.resizeTextMaxSize=22;
        var lrt=lgo.GetComponent<RectTransform>();
        lrt.anchorMin=Vector2.zero; lrt.anchorMax=Vector2.one; lrt.offsetMin=lrt.offsetMax=Vector2.zero;
    }

    void MkMenuItem(Transform parent, string title, string sub, string icon, Color accent,
                    System.Action act, Vector2 a, Vector2 b)
    {
        var go=new GameObject("MI"); go.transform.SetParent(parent,false);
        var bgImg=go.AddComponent<Image>(); bgImg.color=new Color(0.11f,0.14f,0.24f,0.98f);
        var btn=go.AddComponent<Button>();
        var cb=btn.colors;
        cb.normalColor    =new Color(1f,1f,1f,1f);
        cb.highlightedColor=new Color(1.15f,1.15f,1.15f,1f);
        cb.pressedColor   =new Color(0.85f,0.85f,0.85f,1f);
        btn.targetGraphic =bgImg; btn.colors=cb;
        btn.onClick.AddListener(()=>act());
        var rt=go.GetComponent<RectTransform>();
        rt.anchorMin=a; rt.anchorMax=b; rt.offsetMin=rt.offsetMax=Vector2.zero;

        // 左アクセントバー
        var ac=new GameObject("A"); ac.transform.SetParent(go.transform,false);
        ac.AddComponent<Image>().color=accent;
        var acRt=ac.GetComponent<RectTransform>();
        acRt.anchorMin=Vector2.zero; acRt.anchorMax=new Vector2(0.012f,1f);
        acRt.offsetMin=acRt.offsetMax=Vector2.zero;

        // アイコン背景（角丸なしの矩形）
        var ic=new GameObject("IC"); ic.transform.SetParent(go.transform,false);
        ic.AddComponent<Image>().color=new Color(accent.r,accent.g,accent.b,0.22f);
        var icRt=ic.GetComponent<RectTransform>();
        icRt.anchorMin=new Vector2(0.025f,0.15f); icRt.anchorMax=new Vector2(0.115f,0.85f);
        icRt.offsetMin=icRt.offsetMax=Vector2.zero;
        // アイコン文字
        var icTg=new GameObject("L"); icTg.transform.SetParent(ic.transform,false);
        var icT=icTg.AddComponent<Text>();
        icT.font=font; icT.text=icon; icT.color=accent;
        icT.alignment=TextAnchor.MiddleCenter;
        icT.resizeTextForBestFit=true; icT.resizeTextMinSize=8; icT.resizeTextMaxSize=24;
        icT.raycastTarget=false;
        var icTRt=icTg.GetComponent<RectTransform>();
        icTRt.anchorMin=Vector2.zero; icTRt.anchorMax=Vector2.one; icTRt.offsetMin=icTRt.offsetMax=Vector2.zero;

        // タイトル
        var tg=new GameObject("T"); tg.transform.SetParent(go.transform,false);
        var t=tg.AddComponent<Text>();
        t.font=font; t.text=title; t.color=Color.white; t.fontSize=22;
        t.alignment=TextAnchor.MiddleLeft; t.raycastTarget=false;
        var tRt=tg.GetComponent<RectTransform>();
        tRt.anchorMin=new Vector2(0.13f,0.50f); tRt.anchorMax=new Vector2(0.88f,1.0f);
        tRt.offsetMin=tRt.offsetMax=Vector2.zero;

        // サブタイトル
        var sg=new GameObject("S"); sg.transform.SetParent(go.transform,false);
        var s=sg.AddComponent<Text>();
        s.font=font; s.text=sub; s.color=new Color(0.86f,0.82f,1.0f,0.55f); s.fontSize=14;
        s.alignment=TextAnchor.MiddleLeft; s.raycastTarget=false;
        var sRt=sg.GetComponent<RectTransform>();
        sRt.anchorMin=new Vector2(0.13f,0.0f); sRt.anchorMax=new Vector2(0.88f,0.50f);
        sRt.offsetMin=sRt.offsetMax=Vector2.zero;

        // 右矢印
        var ag=new GameObject("AR"); ag.transform.SetParent(go.transform,false);
        var ar=ag.AddComponent<Text>();
        ar.font=font; ar.text="›"; ar.color=new Color(0.78f,0.71f,1.0f,0.50f); ar.fontSize=26;
        ar.alignment=TextAnchor.MiddleCenter; ar.raycastTarget=false;
        var aRt=ag.GetComponent<RectTransform>();
        aRt.anchorMin=new Vector2(0.90f,0f); aRt.anchorMax=Vector2.one;
        aRt.offsetMin=aRt.offsetMax=Vector2.zero;
    }

    void EnsureES()
    {
#if ENABLE_INPUT_SYSTEM
        if (FindObjectOfType<EventSystem>()==null) {
            var es=new GameObject("ES"); es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>(); }
#else
        if (FindObjectOfType<EventSystem>()==null) {
            var es=new GameObject("ES"); es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>(); }
#endif
    }
}
