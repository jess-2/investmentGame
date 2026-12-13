// 메뉴: BlackWhale > 레버리지 증강 바로 보기 (녹화용)
// 켜면(체크 표시) 개발용 태블릿 씬(DevTabletUI)에서 1턴 증강 후보 맨 앞에 '풀베팅 (위험)'이 나오고, 봇들도 이 증강을 고른다.
// 값은 PlayerPrefs에만 저장되고 코드·씬은 바뀌지 않는다. '그리기 턴 바로 보기'와 같이 켜도 된다(1~2턴 자동 진행 때도 풀베팅이 자동 선택됨).
using UnityEditor;
using UnityEngine;

namespace BlackWhale.UI.EditorTools
{
    public static class LeveragePreviewMenu
    {
        private const string Path = "BlackWhale/레버리지 증강 바로 보기 (녹화용)";
        private const string Key = "BlackWhale.LeveragePreview"; // LeverageRules.PreviewPrefKey 와 같은 값

        [MenuItem(Path, false, 132)]
        public static void Toggle()
        {
            bool on = PlayerPrefs.GetInt(Key, 0) != 1;
            PlayerPrefs.SetInt(Key, on ? 1 : 0);
            PlayerPrefs.Save();
            Debug.Log(on ? "[BlackWhale] 레버리지 증강 바로 보기 켜짐: 다음 Play부터 1턴 증강 후보 맨 앞에 '풀베팅 (위험)'이 나옵니다."
                         : "[BlackWhale] 레버리지 증강 바로 보기 꺼짐: 원래대로 증강 후보가 무작위로 나옵니다.");
            if (EditorApplication.isPlaying) Debug.Log("[BlackWhale] 지금 게임은 그대로입니다. Play를 멈췄다가 다시 누르세요.");
        }

        [MenuItem(Path, true)]
        public static bool ToggleValidate()
        {
            Menu.SetChecked(Path, PlayerPrefs.GetInt(Key, 0) == 1);
            return true;
        }
    }
}
