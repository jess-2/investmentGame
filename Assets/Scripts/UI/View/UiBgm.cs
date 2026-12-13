// 배경음악(BGM) 재생기. Assets/Resources/BGM 아래의 CC0 음원을 화면 상태에 따라 전환하며 부드럽게 크로스페이드한다.
// - Prologue: 시작 스토리라인 전개(어둡고 묵직한 분위기)
// - Lobby: 방 만들기 · 참가 · 대기실 화면
// - Info: 정보 탐색 · 증강 선택 · 투자 결과 등 시장 공개 이외의 게임 단계
// - Market: 게임 내 시장 공개(실시간 주가 공개 · 전체 시장 공개) 단계
// 플레이 중이 아니거나(에디터 테스트) 배치 모드면 아무것도 하지 않는다.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlackWhale.UI.View
{
    public static class UiBgm
    {
        public enum Track { None, Prologue, Lobby, Info, Market }

        /// <summary>전체 배경음악 크기(0~1). 효과음(UiSound)보다 한 단계 낮춰 대사·클릭음이 묻히지 않게 한다.</summary>
        public const string VolumePreferenceKey = "BlackWhale.BgmVolume";
        public static float Volume = 0.35f;

        public static void SetVolume(float volume)
        {
            Volume = Mathf.Clamp01(volume);
            PlayerPrefs.SetFloat(VolumePreferenceKey, Volume);
        }

        /// <summary>트랙 전환 시 크로스페이드 시간(초).</summary>
        public static float CrossfadeSeconds = 0.8f;

        /// <summary>음소거 여부.</summary>
        public static bool Muted;

        /// <summary>현재 재생 중(또는 페이드 인 중)인 트랙.</summary>
        public static Track CurrentTrack => _current;

        private static BgmRunner _runner;
        private static Track _current = Track.None;
        private static readonly Dictionary<Track, AudioClip> Clips = new Dictionary<Track, AudioClip>();

        // Enter Play Mode Options로 도메인 리로드가 꺼져 있으므로 Play 시작마다 정적 상태를 초기화한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode()
        {
            _runner = null;
            _current = Track.None;
            Clips.Clear();
            Muted = false;
            Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumePreferenceKey, 0.35f));
        }

        public static void Play(Track track)
        {
            if (!Application.isPlaying || Application.isBatchMode) return;
            if (track == Track.None)
            {
                Stop();
                return;
            }
            if (_current == track && _runner != null && _runner.HasActiveClip) return;
            try
            {
                var clip = LoadClip(track);
                if (clip == null)
                {
                    Debug.LogWarning("UiBgm: 트랙을 찾지 못했습니다 (" + ResourcePath(track) + ")");
                    return;
                }
                _current = track;
                EnsureRunner().TransitionTo(clip, CrossfadeSeconds);
            }
            catch (Exception e)
            {
                Debug.LogWarning("UiBgm: " + e.Message);
            }
        }

        public static void Stop()
        {
            if (!Application.isPlaying || Application.isBatchMode) return;
            if (_current == Track.None) return;
            _current = Track.None;
            if (_runner != null) _runner.TransitionTo(null, CrossfadeSeconds);
        }

        public static void ToggleMute()
        {
            Muted = !Muted;
        }

        private static string ResourcePath(Track track)
        {
            switch (track)
            {
                case Track.Prologue: return "BGM/BGM_Prologue";
                case Track.Lobby: return "BGM/BGM_Lobby";
                case Track.Info: return "BGM/BGM_Info";
                case Track.Market: return "BGM/BGM_Market";
                default: return null;
            }
        }

        private static AudioClip LoadClip(Track track)
        {
            if (Clips.TryGetValue(track, out var cached) && cached != null) return cached;
            string path = ResourcePath(track);
            if (string.IsNullOrEmpty(path)) return null;
            var clip = Resources.Load<AudioClip>(path);
            // 시장 공개 트랙 확정 전에는 후보 1번(BGM_Market_1)을 기본으로 재생한다.
            if (clip == null && track == Track.Market) clip = Resources.Load<AudioClip>("BGM/BGM_Market_1");
            if (clip != null) Clips[track] = clip;
            return clip;
        }

        private static BgmRunner EnsureRunner()
        {
            if (_runner != null) return _runner;
            var go = new GameObject("UiBgm");
            UnityEngine.Object.DontDestroyOnLoad(go);

            // 씬에 활성 AudioListener가 없을 때만 추가해 중복 리스너 경고를 피한다.
            var listeners = UnityEngine.Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            bool hasActiveListener = false;
            foreach (var l in listeners)
            {
                if (l.isActiveAndEnabled) { hasActiveListener = true; break; }
            }
            if (!hasActiveListener) go.AddComponent<AudioListener>();
            if (AudioListener.volume <= 0f) AudioListener.volume = 1f;

            _runner = go.AddComponent<BgmRunner>();
            _runner.Initialize();
            return _runner;
        }

        private sealed class BgmRunner : MonoBehaviour
        {
            private AudioSource _active;
            private AudioSource _fading;
            private float _fadeDuration = 0.8f;
            private float _fadeElapsed;
            private float _activeGain;
            private float _fadingStartVol;
            private bool _fadingInProgress;

            public bool HasActiveClip => _active != null && _active.clip != null && _active.isPlaying;

            public void Initialize()
            {
                _active = CreateSource();
                _fading = CreateSource();
            }

            private AudioSource CreateSource()
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = true;
                src.spatialBlend = 0f;
                src.ignoreListenerPause = true;
                src.ignoreListenerVolume = false;
                src.volume = 0f;
                return src;
            }

            public void TransitionTo(AudioClip nextClip, float duration)
            {
                if (_active == null || _fading == null) Initialize();

                // 이미 같은 클립이 재생 중이면 그대로 유지한다.
                if (nextClip != null && _active.clip == nextClip && _active.isPlaying) return;

                // 이전 페이드 아웃 소스가 아직 돌고 있으면 정리하고, 현재 활성 소스를 페이드 아웃으로 넘긴다.
                if (_fading.isPlaying) _fading.Stop();
                _fading.clip = null;
                _fading.volume = 0f;

                var prev = _active;
                _active = _fading;
                _fading = prev;

                _fadingStartVol = _fading.isPlaying ? _activeGain : 0f;
                _activeGain = 0f;
                _fadeDuration = Mathf.Max(0.05f, duration);
                _fadeElapsed = 0f;
                _fadingInProgress = true;

                _active.clip = nextClip;
                _active.volume = 0f;
                if (nextClip != null)
                {
                    _active.time = 0f;
                    _active.Play();
                }
                else
                {
                    _active.Stop();
                }
            }

            private void Update()
            {
                float target = Muted ? 0f : Mathf.Clamp01(Volume);
                if (_fadingInProgress)
                {
                    _fadeElapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                    float t = Mathf.Clamp01(_fadeElapsed / _fadeDuration);
                    _activeGain = t;
                    if (_active != null && _active.clip != null)
                        _active.volume = _activeGain * target;
                    if (_fading != null && _fading.isPlaying)
                        _fading.volume = Mathf.Lerp(_fadingStartVol, 0f, t) * target;

                    if (t >= 1f)
                    {
                        _fadingInProgress = false;
                        if (_fading != null)
                        {
                            _fading.Stop();
                            _fading.clip = null;
                            _fading.volume = 0f;
                        }
                    }
                }
                else if (_active != null && _active.clip != null)
                {
                    _active.volume = target;
                }
            }
        }
    }
}
