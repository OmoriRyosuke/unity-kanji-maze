using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instance { get; private set; }

    AudioSource bgmSource;
    AudioSource seSource;
    string currentBGM = "";

    float bgmVol;
    float seVol;

    void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        bgmSource = gameObject.AddComponent<AudioSource>();
        bgmSource.loop = true;
        bgmSource.playOnAwake = false;

        seSource = gameObject.AddComponent<AudioSource>();
        seSource.loop = false;
        seSource.playOnAwake = false;

        bgmVol = PlayerPrefs.GetFloat("BGMVol", 0.7f);
        seVol  = PlayerPrefs.GetFloat("SEVol",  1.0f);
        bgmSource.volume = bgmVol;
        seSource.volume  = seVol;
    }

    public float BGMVolume => bgmVol;
    public float SEVolume  => seVol;

    public void PlayBGM(string clipName)
    {
        if (currentBGM == clipName && bgmSource.isPlaying) return;
        var clip = Resources.Load<AudioClip>($"Audio/{clipName}");
        if (clip == null) { Debug.LogWarning($"[AudioManager] BGM not found: {clipName}"); return; }
        bgmSource.clip   = clip;
        bgmSource.volume = bgmVol;
        bgmSource.Play();
        currentBGM = clipName;
    }

    public void PlaySE(string clipName)
    {
        var clip = Resources.Load<AudioClip>($"Audio/{clipName}");
        if (clip == null) { Debug.LogWarning($"[AudioManager] SE not found: {clipName}"); return; }
        seSource.PlayOneShot(clip, seVol);
    }

    public void SetBGMVolume(float v)
    {
        bgmVol = Mathf.Clamp01(v);
        bgmSource.volume = bgmVol;
        PlayerPrefs.SetFloat("BGMVol", bgmVol);
    }

    public void SetSEVolume(float v)
    {
        seVol = Mathf.Clamp01(v);
        PlayerPrefs.SetFloat("SEVol", seVol);
    }
}
