using System.Linq;
using System.Reflection;
using BlackWhale.UI.Dev;
using BlackWhale.UI.View;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlackWhale.UI.Tests
{
    public class GameSettingsPanelTests
    {
        [Test]
        public void SettingsButtonOpensPanelAndBackPreservesConnectionFields()
        {
            var root = new GameObject("SettingsFlowTest");
            bool hadEventSystem = Object.FindAnyObjectByType<EventSystem>() != null;
            try
            {
                var bootstrap = root.AddComponent<DevTabletBootstrap>();
                Invoke(bootstrap, "Start");
                Invoke(bootstrap, "FinishPrologue");
                var name = root.GetComponentsInChildren<InputField>(true).Single(f => f.name == "Nickname");
                name.text = "설정테스트";
                var connection = root.GetComponentsInChildren<RectTransform>(true).Single(t => t.name == "ConnectionScreen");
                var gear = root.GetComponentsInChildren<Button>(true).Single(b => b.name == "OpenSettings");
                Assert.IsTrue(gear.gameObject.activeInHierarchy);
                gear.onClick.Invoke();
                Assert.IsFalse(connection.gameObject.activeSelf);
                var panel = root.GetComponentInChildren<GameSettingsPanel>();
                Assert.IsNotNull(panel);
                Assert.AreEqual(3, panel.GetComponentsInChildren<Button>().Count(b => b.name.StartsWith("Resolution")));
                panel.GetComponentsInChildren<Button>().Single(b => b.name == "BackFromSettings").onClick.Invoke();
                Assert.IsTrue(connection.gameObject.activeSelf);
                Assert.AreEqual("설정테스트", name.text);
                Assert.IsNull(root.GetComponentInChildren<GameSettingsPanel>());
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (!hadEventSystem)
                {
                    var events = Object.FindAnyObjectByType<EventSystem>();
                    if (events != null) Object.DestroyImmediate(events.gameObject);
                }
            }
        }

        [Test]
        public void SliderChangesBgmOnlyAndRemembersVolumeWhenReopened()
        {
            float originalVolume = UiBgm.Volume;
            bool hadPreference = PlayerPrefs.HasKey(UiBgm.VolumePreferenceKey);
            float originalPreference = PlayerPrefs.GetFloat(UiBgm.VolumePreferenceKey);
            float listenerVolume = AudioListener.volume;
            float effectsVolume = UiSound.Volume;
            var root = new GameObject("SettingsVolumeTest", typeof(RectTransform));
            try
            {
                var panel = GameSettingsPanel.Create((RectTransform)root.transform, null);
                var slider = panel.GetComponentsInChildren<Slider>().Single(s => s.name == "BgmVolumeSlider");
                slider.value = 0f;
                Assert.AreEqual(0f, UiBgm.Volume);
                slider.value = .72f;
                Assert.AreEqual(.72f, UiBgm.Volume, .001f);
                Assert.AreEqual(.72f, PlayerPrefs.GetFloat(UiBgm.VolumePreferenceKey), .001f);
                Assert.AreEqual(listenerVolume, AudioListener.volume);
                Assert.AreEqual(effectsVolume, UiSound.Volume);
                panel.Close();
                panel = GameSettingsPanel.Create((RectTransform)root.transform, null);
                Assert.AreEqual(.72f, panel.GetComponentInChildren<Slider>().value, .001f);
                panel.Close();
            }
            finally
            {
                Object.DestroyImmediate(root);
                UiBgm.Volume = originalVolume;
                if (hadPreference) PlayerPrefs.SetFloat(UiBgm.VolumePreferenceKey, originalPreference);
                else PlayerPrefs.DeleteKey(UiBgm.VolumePreferenceKey);
                PlayerPrefs.Save();
            }
        }

        private static void Invoke(object target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
    }
}
