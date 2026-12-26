using UnityEngine;
using UnityEngine.UI;
#if UNITY_ADS
using UnityEngine.Advertisements;
#endif

/// ================================================================
///  MobileAdManager — Android 広告管理 & モバイル画面調整
/// ================================================================
///
///  【セットアップ手順】
///  1. Unity Hub で「Android Build Support」をインストール済みか確認
///  2. Unityメニュー → File → Build Settings → Android → Switch Platform
///  3. https://dashboard.unity3d.com でゲームを登録して Game ID を取得
///  4. 下の ANDROID_GAME_ID に取得したIDを貼り付ける
///  5. リリース時は TEST_MODE を false に変更
///  6. このスクリプトを KanjiConcentrationGame と同じ GameObject に追加
///
///  【広告の仕組み】
///  ゲーム画面(KanjiUI) → モード選択(ModeSelect) に遷移したタイミングで
///  インタースティシャル広告（全画面広告）を表示する。
///  ゲームプレイ中は広告は出ない。
/// ================================================================

public class MobileAdManager : MonoBehaviour
#if UNITY_ADS
    , IUnityAdsInitializationListener
    , IUnityAdsLoadListener
    , IUnityAdsShowListener
#endif
{
    // ── 設定（ここを変更する）──────────────────────────────────────
    const string ANDROID_GAME_ID = "YOUR_ANDROID_GAME_ID"; // ← Unity Dashboardで取得したIDに変更
    const string AD_UNIT_ID      = "Interstitial_Android";
    const bool   TEST_MODE       = true;  // リリース時は false に変更

    // ── 参照解像度（縦画面スマホ基準）──────────────────────────────
    const float REF_WIDTH  = 1080f;
    const float REF_HEIGHT = 1920f;

    // ── 内部状態 ────────────────────────────────────────────────────
    bool   adLoaded       = false;
    string prevCanvas     = "";

    // ════════════════════════════════════════════════════════════════
    //  初期化
    // ════════════════════════════════════════════════════════════════
    void Start()
    {
        // 画面を縦向きに固定
        Screen.orientation = ScreenOrientation.Portrait;

        // Canvasスケーラーをモバイル向けに設定（0.5秒ごとに適用）
        InvokeRepeating(nameof(ApplyCanvasScaler), 0f, 0.5f);

#if UNITY_ADS && UNITY_ANDROID
        if (!Advertisement.isInitialized && ANDROID_GAME_ID != "YOUR_ANDROID_GAME_ID")
            Advertisement.Initialize(ANDROID_GAME_ID, TEST_MODE, this);
        else if (ANDROID_GAME_ID == "YOUR_ANDROID_GAME_ID")
            Debug.LogWarning("[MobileAdManager] ANDROID_GAME_ID が未設定です。Unity Dashboardで取得してください。");
#endif
    }

    // ════════════════════════════════════════════════════════════════
    //  CanvasScaler をモバイル向けに設定
    // ════════════════════════════════════════════════════════════════
    void ApplyCanvasScaler()
    {
        foreach (var scaler in FindObjectsOfType<CanvasScaler>())
        {
            if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ConstantPixelSize)
            {
                scaler.uiScaleMode       = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(REF_WIDTH, REF_HEIGHT);
                scaler.screenMatchMode   = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  ゲーム状態の監視（0.2秒ごとに確認）
    // ════════════════════════════════════════════════════════════════
    void OnEnable()  => InvokeRepeating(nameof(CheckCanvasTransition), 0.2f, 0.2f);
    void OnDisable() => CancelInvoke(nameof(CheckCanvasTransition));

    void CheckCanvasTransition()
    {
        string current = GetActiveCanvasName();

        // ゲーム終了検知: KanjiUI → ModeSelect への遷移
        if (prevCanvas == "KanjiUI" && current == "ModeSelect")
            ShowAd();

        // ModeSelect になったら次の広告をプリロード
        if (current == "ModeSelect" && prevCanvas != "ModeSelect")
            LoadAd();

        prevCanvas = current;
    }

    string GetActiveCanvasName()
    {
        foreach (var c in FindObjectsOfType<Canvas>())
        {
            string n = c.gameObject.name;
            if (n == "KanjiUI" || n == "ModeSelect" || n == "KanjiSelect")
                return n;
        }
        return "";
    }

    // ════════════════════════════════════════════════════════════════
    //  Unity Ads 広告の読み込み・表示
    // ════════════════════════════════════════════════════════════════
    void LoadAd()
    {
#if UNITY_ADS && UNITY_ANDROID
        if (Advertisement.isInitialized && !adLoaded)
            Advertisement.Load(AD_UNIT_ID, this);
#endif
    }

    void ShowAd()
    {
#if UNITY_ADS && UNITY_ANDROID
        if (adLoaded)
        {
            adLoaded = false;
            Advertisement.Show(AD_UNIT_ID, this);
        }
#endif
    }

    // ════════════════════════════════════════════════════════════════
    //  Unity Ads コールバック
    // ════════════════════════════════════════════════════════════════
#if UNITY_ADS
    public void OnInitializationComplete()
    {
        Debug.Log("[MobileAdManager] Unity Ads 初期化完了");
        LoadAd();
    }

    public void OnInitializationFailed(UnityAdsInitializationError error, string message)
        => Debug.LogWarning($"[MobileAdManager] 初期化失敗: {error} - {message}");

    public void OnUnityAdsAdLoaded(string adUnitId)
    {
        adLoaded = true;
        Debug.Log($"[MobileAdManager] 広告読み込み完了: {adUnitId}");
    }

    public void OnUnityAdsFailedToLoad(string adUnitId, UnityAdsLoadError error, string message)
        => Debug.LogWarning($"[MobileAdManager] 広告読み込み失敗: {adUnitId} - {error}: {message}");

    public void OnUnityAdsShowComplete(string adUnitId, UnityAdsShowCompletionState state)
    {
        Debug.Log($"[MobileAdManager] 広告表示完了: {adUnitId}");
        LoadAd(); // 次の広告をプリロード
    }

    public void OnUnityAdsShowFailure(string adUnitId, UnityAdsShowError error, string message)
        => Debug.LogWarning($"[MobileAdManager] 広告表示失敗: {adUnitId} - {error}: {message}");

    public void OnUnityAdsShowStart(string adUnitId) { }
    public void OnUnityAdsShowClick(string adUnitId) { }
#endif
}
