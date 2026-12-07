using System;
using System.Collections.Generic;
using BlackWhale.Shared;
using BlackWhale.UI.View;
using UnityEngine;
using UnityEngine.UI;

namespace BlackWhale.UI.Dev
{
    public sealed class AugmentLabPanel : MonoBehaviour
    {
        private sealed class AugmentRowEntry
        {
            public string Id;
            public Button Button;
            public Text CatLabel;
            public Text NameLabel;
        }

        private static readonly (string Key, string Title, Color Accent, bool ShowWhenEmpty, string EmptyNote)[] CategorySections =
        {
            ("위험", "위험", new Color32(0xE5, 0x45, 0x52, 0xFF), true, ""),
            ("장기", "장기", new Color32(0xE8, 0xA8, 0x38, 0xFF), true, ""),
            ("분산", "분산", new Color32(0x2B, 0xB8, 0x9C, 0xFF), true, ""),
            ("아이템", "아이템 (추후 추가예정)", new Color32(0x8E, 0x7A, 0xD8, 0xFF), true, "추후 추가 예정"),
            ("공격", "공격", new Color32(0xFF, 0x3B, 0x3B, 0xFF), false, ""),
            ("기타", "기타", new Color32(0x8A, 0x8A, 0x96, 0xFF), false, "")
        };

        private string selectedId;
        private Action<string> onStartPractice;
        private bool closed;
        private RectTransform detailContent, editContent, listContent;
        private Button[] tabButtons;
        private RectTransform artworkSlot;
        private Text idLabel, nameLabel, categoryLabel, descLabel, effectLabel, imagePathLabel;
        private InputField nameField, categoryField, descField, imageField;
        private readonly List<AugmentRowEntry> listEntries = new List<AugmentRowEntry>();
        private Action closeCallback;

        public static AugmentLabPanel Create(RectTransform parent, Action onClose, Action<string> onStartPractice)
        {
            var root = UiKit.Panel(parent, "AugmentLabPanel", Palette.Background, raycast: true).rectTransform;
            UiKit.Stretch(root);
            var panel = root.gameObject.AddComponent<AugmentLabPanel>();
            panel.onStartPractice = onStartPractice;
            panel.closeCallback = onClose;
            panel.Build(root);
            return panel;
        }

        private void Build(RectTransform root)
        {
            PixelBackdrop.Create(root);
            var header = UiKit.Panel(root, "LabHeader", Palette.Screen, raycast: true).rectTransform;
            header.anchorMin = new Vector2(0, 1); header.anchorMax = Vector2.one;
            header.offsetMin = new Vector2(0, -48); header.offsetMax = Vector2.zero;
            var title = UiKit.Label(header, "증강 실험실", 20, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            UiKit.Stretch(title.rectTransform, 20, 8, 200, 8);
            var closeBtn = UiKit.Button(header, "닫기", 13, Palette.Card, Palette.Text, Close);
            closeBtn.name = "CloseAugmentLab";
            UiKit.Place((RectTransform)closeBtn.transform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(-16, 0), new Vector2(80, 30));

            var leftPanel = UiKit.Panel(root, "AugmentListPanel", Palette.Screen).rectTransform;
            leftPanel.anchorMin = Vector2.zero; leftPanel.anchorMax = new Vector2(0.3f, 1);
            leftPanel.offsetMin = Vector2.zero; leftPanel.offsetMax = new Vector2(-1, -48);
            var rightPanel = UiKit.Rect(root, "AugmentDetailPanel");
            rightPanel.anchorMin = new Vector2(0.3f, 0); rightPanel.anchorMax = Vector2.one;
            rightPanel.offsetMin = new Vector2(1, 0); rightPanel.offsetMax = new Vector2(0, -48);

            BuildAugmentList(leftPanel);
            BuildRightPanel(rightPanel);
            SelectAugment(listEntries.Count > 0 ? listEntries[0].Id : StockRules.Augments[0]);
        }

        private static string CategoryKeyOf(string id)
        {
            string raw = (StockRules.Category(id) ?? "").Trim();
            if (raw.Contains("위험")) return "위험";
            if (raw.Contains("장기")) return "장기";
            if (raw.Contains("분산")) return "분산";
            if (raw.Contains("아이템")) return "아이템";
            if (raw.Contains("공격")) return "공격";
            return "기타";
        }

        private void BuildAugmentList(RectTransform parent)
        {
            var listTitle = UiKit.Label(parent, "전체 증강 · 분류별 (" + StockRules.Augments.Length + ")", 14, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            listTitle.rectTransform.anchorMin = new Vector2(0, 1); listTitle.rectTransform.anchorMax = Vector2.one;
            listTitle.rectTransform.offsetMin = new Vector2(12, -40); listTitle.rectTransform.offsetMax = new Vector2(-8, 0);

            var scrollGo = new GameObject("AugmentScroll", typeof(RectTransform), typeof(ScrollRect));
            var scrollRT = (RectTransform)scrollGo.transform;
            scrollRT.SetParent(parent, false);
            scrollRT.anchorMin = Vector2.zero; scrollRT.anchorMax = Vector2.one;
            scrollRT.offsetMin = Vector2.zero; scrollRT.offsetMax = new Vector2(0, -42);
            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 20;

            var viewport = UiKit.Rect(scroll.transform, "Viewport");
            viewport.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0.01f);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            scroll.viewport = viewport;

            listContent = UiKit.Rect(viewport, "Content");
            listContent.anchorMin = new Vector2(0, 1); listContent.anchorMax = new Vector2(1, 1);
            listContent.pivot = new Vector2(0.5f, 1);
            listContent.offsetMin = listContent.offsetMax = Vector2.zero;
            var layout = listContent.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 3; layout.padding = new RectOffset(4, 4, 4, 8);
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlHeight = false; layout.childForceExpandHeight = false;
            layout.childControlWidth = true; layout.childForceExpandWidth = true;
            listContent.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = listContent;

            RebuildAugmentList();
        }

        private void RebuildAugmentList()
        {
            if (listContent == null) return;
            listEntries.Clear();
            for (int i = listContent.childCount - 1; i >= 0; i--)
            {
                var child = listContent.GetChild(i);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }

            var grouped = new Dictionary<string, List<string>>();
            foreach (var section in CategorySections) grouped[section.Key] = new List<string>();
            foreach (string id in StockRules.Augments)
            {
                string key = CategoryKeyOf(id);
                if (!grouped.TryGetValue(key, out var bucket)) bucket = grouped["기타"];
                bucket.Add(id);
            }

            foreach (var section in CategorySections)
            {
                var ids = grouped[section.Key];
                if (ids.Count == 0 && !section.ShowWhenEmpty) continue;

                // 분류 섹션 헤더
                var headerGo = new GameObject("CategoryHeader_" + section.Key, typeof(RectTransform));
                headerGo.transform.SetParent(listContent, false);
                var headerRT = (RectTransform)headerGo.transform;
                var headerLe = headerGo.AddComponent<LayoutElement>(); headerLe.preferredHeight = 28; headerLe.flexibleWidth = 1;
                var headerBg = headerGo.AddComponent<Image>(); headerBg.color = Palette.Background;

                var accentBar = UiKit.Panel(headerRT, "AccentBar", section.Accent);
                accentBar.rectTransform.anchorMin = new Vector2(0, 0); accentBar.rectTransform.anchorMax = new Vector2(0, 1);
                accentBar.rectTransform.offsetMin = new Vector2(0, 2); accentBar.rectTransform.offsetMax = new Vector2(4, -2);

                string headerText = ids.Count > 0 ? $"{section.Title} ({ids.Count})" : section.Title;
                var headerLbl = UiKit.Label(headerRT, headerText, 12, section.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
                headerLbl.rectTransform.anchorMin = Vector2.zero; headerLbl.rectTransform.anchorMax = Vector2.one;
                headerLbl.rectTransform.offsetMin = new Vector2(10, 0); headerLbl.rectTransform.offsetMax = new Vector2(-6, 0);

                if (ids.Count == 0)
                {
                    var emptyGo = new GameObject("CategoryEmpty_" + section.Key, typeof(RectTransform));
                    emptyGo.transform.SetParent(listContent, false);
                    var emptyRT = (RectTransform)emptyGo.transform;
                    var emptyLe = emptyGo.AddComponent<LayoutElement>(); emptyLe.preferredHeight = 32; emptyLe.flexibleWidth = 1;
                    var emptyBg = emptyGo.AddComponent<Image>(); emptyBg.color = new Color(Palette.Card.r, Palette.Card.g, Palette.Card.b, 0.55f);
                    var emptyLbl = UiKit.Label(emptyRT, string.IsNullOrEmpty(section.EmptyNote) ? "등록된 증강 없음" : section.EmptyNote,
                        12, Palette.DisabledText, TextAnchor.MiddleLeft, FontStyle.Italic);
                    emptyLbl.rectTransform.anchorMin = Vector2.zero; emptyLbl.rectTransform.anchorMax = Vector2.one;
                    emptyLbl.rectTransform.offsetMin = new Vector2(14, 0); emptyLbl.rectTransform.offsetMax = new Vector2(-6, 0);
                    continue;
                }

                foreach (string id in ids)
                {
                    string capturedId = id;
                    var rowGo = new GameObject("AugmentRow_" + id, typeof(RectTransform));
                    rowGo.transform.SetParent(listContent, false);
                    var rowRT = (RectTransform)rowGo.transform;
                    var le = rowGo.AddComponent<LayoutElement>(); le.preferredHeight = 52; le.flexibleWidth = 1;
                    var rowBg = rowGo.AddComponent<Image>(); rowBg.color = Palette.Card;
                    var rowBtn = rowGo.AddComponent<Button>(); rowBtn.targetGraphic = rowBg;
                    rowBtn.name = "AugmentRow_" + id;

                    var catLbl = UiKit.Label(rowRT, StockRules.Category(id), 11, Palette.SubText, TextAnchor.MiddleLeft);
                    catLbl.rectTransform.anchorMin = new Vector2(0, 1); catLbl.rectTransform.anchorMax = new Vector2(1, 1);
                    catLbl.rectTransform.offsetMin = new Vector2(14, -22); catLbl.rectTransform.offsetMax = new Vector2(-4, 0);
                    var nameLbl = UiKit.Label(rowRT, StockRules.Name(id), 14, Palette.Text, TextAnchor.MiddleLeft, FontStyle.Bold);
                    nameLbl.rectTransform.anchorMin = Vector2.zero; nameLbl.rectTransform.anchorMax = new Vector2(1, 1);
                    nameLbl.rectTransform.offsetMin = new Vector2(14, 4); nameLbl.rectTransform.offsetMax = new Vector2(-4, -20);

                    rowBtn.onClick.AddListener(() => SelectAugment(capturedId));
                    listEntries.Add(new AugmentRowEntry { Id = id, Button = rowBtn, CatLabel = catLbl, NameLabel = nameLbl });
                }
            }
        }

        private void BuildRightPanel(RectTransform parent)
        {
            var tabBar = UiKit.Panel(parent, "TabBar", Palette.Screen, raycast: true).rectTransform;
            tabBar.anchorMin = new Vector2(0, 1); tabBar.anchorMax = Vector2.one;
            tabBar.offsetMin = new Vector2(0, -40); tabBar.offsetMax = Vector2.zero;
            tabButtons = new Button[2];
            string[] tabNames = { "상세 보기 / 효과", "텍스트 · 그림 편집" };
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                tabButtons[i] = UiKit.Button(tabBar, tabNames[i], 14, i == 0 ? Palette.Accent : Palette.AccentSoft, i == 0 ? Color.white : Palette.Accent, () => SwitchTab(idx));
                tabButtons[i].name = i == 0 ? "TabDetail" : "TabEdit";
                var rt = (RectTransform)tabButtons[i].transform;
                rt.anchorMin = new Vector2(i * 0.5f, 0); rt.anchorMax = new Vector2((i + 1) * 0.5f, 1);
                rt.offsetMin = new Vector2(1, 1); rt.offsetMax = new Vector2(-1, -1);
            }

            detailContent = UiKit.Rect(parent, "DetailContent");
            detailContent.anchorMin = Vector2.zero; detailContent.anchorMax = Vector2.one;
            detailContent.offsetMin = Vector2.zero; detailContent.offsetMax = new Vector2(0, -40);
            BuildDetailContent(detailContent);

            editContent = UiKit.Rect(parent, "EditContent");
            editContent.anchorMin = Vector2.zero; editContent.anchorMax = Vector2.one;
            editContent.offsetMin = Vector2.zero; editContent.offsetMax = new Vector2(0, -40);
            BuildEditContent(editContent);
            editContent.gameObject.SetActive(false);
        }

        private void BuildDetailContent(RectTransform parent)
        {
            artworkSlot = UiKit.Rect(parent, "ArtworkSlot");
            artworkSlot.anchorMin = new Vector2(0.5f, 1); artworkSlot.anchorMax = new Vector2(0.5f, 1);
            artworkSlot.offsetMin = new Vector2(-80, -176); artworkSlot.offsetMax = new Vector2(80, -16);

            imagePathLabel = UiKit.Label(parent, "", 11, Palette.SubText, TextAnchor.MiddleCenter);
            imagePathLabel.rectTransform.anchorMin = new Vector2(0, 1); imagePathLabel.rectTransform.anchorMax = new Vector2(1, 1);
            imagePathLabel.rectTransform.offsetMin = new Vector2(16, -200); imagePathLabel.rectTransform.offsetMax = new Vector2(-16, -180);

            idLabel = UiKit.Label(parent, "", 11, Palette.SubText, TextAnchor.MiddleCenter);
            idLabel.rectTransform.anchorMin = new Vector2(0, 1); idLabel.rectTransform.anchorMax = new Vector2(1, 1);
            idLabel.rectTransform.offsetMin = new Vector2(16, -220); idLabel.rectTransform.offsetMax = new Vector2(-16, -200);

            categoryLabel = UiKit.Label(parent, "", 13, Palette.SubText, TextAnchor.MiddleCenter, FontStyle.Bold);
            categoryLabel.rectTransform.anchorMin = new Vector2(0, 1); categoryLabel.rectTransform.anchorMax = new Vector2(1, 1);
            categoryLabel.rectTransform.offsetMin = new Vector2(16, -244); categoryLabel.rectTransform.offsetMax = new Vector2(-16, -222);

            nameLabel = UiKit.Label(parent, "", 22, Palette.Accent, TextAnchor.MiddleCenter, FontStyle.Bold);
            nameLabel.rectTransform.anchorMin = new Vector2(0, 1); nameLabel.rectTransform.anchorMax = new Vector2(1, 1);
            nameLabel.rectTransform.offsetMin = new Vector2(16, -280); nameLabel.rectTransform.offsetMax = new Vector2(-16, -246);

            descLabel = UiKit.Label(parent, "", 14, Palette.Text, TextAnchor.UpperLeft);
            descLabel.rectTransform.anchorMin = new Vector2(0, 1); descLabel.rectTransform.anchorMax = new Vector2(1, 1);
            descLabel.rectTransform.offsetMin = new Vector2(24, -370); descLabel.rectTransform.offsetMax = new Vector2(-24, -288);
            descLabel.resizeTextForBestFit = true; descLabel.resizeTextMinSize = 11; descLabel.resizeTextMaxSize = 14;

            var effectBox = UiKit.Panel(parent, "AugmentEffectBox", Palette.Card).rectTransform;
            effectBox.anchorMin = new Vector2(0, 1); effectBox.anchorMax = new Vector2(1, 1);
            effectBox.offsetMin = new Vector2(24, -500); effectBox.offsetMax = new Vector2(-24, -380);
            var effectTitle = UiKit.Label(effectBox, "증강 효과 확인 (실험실)", 13, Palette.Accent, TextAnchor.MiddleLeft, FontStyle.Bold);
            effectTitle.rectTransform.anchorMin = new Vector2(0, 1); effectTitle.rectTransform.anchorMax = new Vector2(1, 1);
            effectTitle.rectTransform.offsetMin = new Vector2(12, -28); effectTitle.rectTransform.offsetMax = new Vector2(-12, -6);
            effectLabel = UiKit.Label(effectBox, "", 13, Palette.Text, TextAnchor.UpperLeft);
            effectLabel.rectTransform.anchorMin = Vector2.zero; effectLabel.rectTransform.anchorMax = Vector2.one;
            effectLabel.rectTransform.offsetMin = new Vector2(12, 10); effectLabel.rectTransform.offsetMax = new Vector2(-12, -32);

            var practiceBtn = UiKit.Button(parent, "이 증강으로 1라운드 연습", 15, Palette.Accent, Color.white, () => onStartPractice?.Invoke(selectedId));
            practiceBtn.name = "StartAugmentPractice";
            UiKit.Place((RectTransform)practiceBtn.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 20), new Vector2(260, 44));
        }

        private void BuildEditContent(RectTransform parent)
        {
            float y = 20;
            MakeEditRow(parent, "분류", ref y, 36, out categoryField, "(위험) / (장기) / (분산) / (아이템)");
            MakeEditRow(parent, "이름", ref y, 36, out nameField, "증강 이름");
            MakeEditRow(parent, "설명", ref y, 110, out descField, "증강 효과 설명", multiline: true);
            MakeEditRow(parent, "이미지 경로 (Resources/)", ref y, 36, out imageField, "예: Augments/MAJOR_SHAREHOLDER");

            var saveBtn = UiKit.Button(parent, "저장", 14, Palette.Accent, Color.white, SaveEdit);
            saveBtn.name = "SaveAugmentEdit";
            UiKit.Place((RectTransform)saveBtn.transform, new Vector2(.3f, 1), new Vector2(.3f, 1), new Vector2(0, -(y + 22)), new Vector2(140, 40));

            var resetBtn = UiKit.Button(parent, "초기화", 14, Palette.Card, Palette.Text, ResetEdit);
            resetBtn.name = "ResetAugmentEdit";
            UiKit.Place((RectTransform)resetBtn.transform, new Vector2(.7f, 1), new Vector2(.7f, 1), new Vector2(0, -(y + 22)), new Vector2(140, 40));
        }

        private void MakeEditRow(RectTransform parent, string label, ref float y, float height, out InputField field, string placeholder, bool multiline = false)
        {
            var cap = UiKit.Label(parent, label, 13, Palette.SubText, TextAnchor.MiddleLeft);
            cap.rectTransform.anchorMin = new Vector2(0, 1); cap.rectTransform.anchorMax = new Vector2(1, 1);
            cap.rectTransform.offsetMin = new Vector2(20, -y - 20); cap.rectTransform.offsetMax = new Vector2(-20, -y);
            y += 22;
            field = UiKit.NumberInput(parent, "", 14);
            field.characterLimit = 0;
            field.contentType = InputField.ContentType.Standard;
            field.lineType = multiline ? InputField.LineType.MultiLineNewline : InputField.LineType.SingleLine;
            ((Text)field.placeholder).text = placeholder;
            var fieldRt = (RectTransform)field.transform;
            fieldRt.anchorMin = new Vector2(0, 1); fieldRt.anchorMax = new Vector2(1, 1);
            fieldRt.offsetMin = new Vector2(16, -y - height); fieldRt.offsetMax = new Vector2(-16, -y);
            y += height + 14;
        }

        private void SelectAugment(string id)
        {
            selectedId = id;
            for (int i = 0; i < listEntries.Count; i++)
            {
                var entry = listEntries[i];
                bool active = entry.Id == id;
                entry.Button.GetComponent<Image>().color = active ? Palette.Accent : Palette.Card;
                entry.CatLabel.text = StockRules.Category(entry.Id);
                entry.NameLabel.text = StockRules.Name(entry.Id);
                entry.NameLabel.color = active ? Color.white : Palette.Text;
                entry.CatLabel.color = active ? Color.white : Palette.SubText;
            }
            if (idLabel) idLabel.text = "ID: " + id;
            if (imagePathLabel) imagePathLabel.text = "이미지: Resources/" + AugmentArtwork.ResourcePathOf(id) + (AugmentArtwork.SpriteOf(id) == null ? " (이미지 없음)" : "");
            if (categoryLabel) categoryLabel.text = StockRules.Category(id);
            if (nameLabel) nameLabel.text = StockRules.Name(id);
            if (descLabel) descLabel.text = StockRules.Description(id);
            if (effectLabel) effectLabel.text = EffectPreview(id);
            if (artworkSlot)
            {
                foreach (Transform c in artworkSlot) Destroy(c.gameObject);
                AugmentArtwork.Create(artworkSlot, id, 156);
            }
            if (nameField) nameField.text = StockRules.Name(id);
            if (categoryField) categoryField.text = StockRules.Category(id);
            if (descField) descField.text = StockRules.Description(id);
            if (imageField) imageField.text = AugmentArtwork.ResourcePathOf(id);
        }

        private static string EffectPreview(string id)
        {
            string summary;
            switch (id)
            {
                case "MAJOR_SHAREHOLDER":
                    summary = "• 적용: 11주 이상 보유 기업\n• 최대 15주 보유 · 10주 초과분 수익 4배 (15주 시 총 2배)";
                    break;
                case "DIVERSIFY":
                    summary = "• 적용: 모든 보유 기업\n• 손실 항상 40% 감소 · 3기업 각 3주씩 8일 보유 시 수익 1.5배";
                    break;
                case "LONG_TERM":
                    summary = "• 적용: 턴당 최대 2개 기업\n• 연속 10일 이상 보유 시 해당 구간 수익 2배";
                    break;
                case "STEADY_BUY":
                    summary = "• 적용: 턴당 최대 2개 기업\n• 서로 다른 날 3번+ 나눠 매수 & 15일+ 보유 시 수익 3배";
                    break;
                case "HOLD_TO_END":
                    summary = "• 적용: 1개 기업 한정\n• 20일+ 보유 & 마지막 날(30일)까지 미매도 시 수익 4배";
                    break;
                case "HIDDEN_LOSS_CONTROL":
                    summary = "• 적용: 모든 기업\n• 26~30일 히든 구간 손실 0.5배 · 수익 2배";
                    break;
                case ReverseRules.Id:
                    summary = "• 적용: 실시간 매매 중 턴당 1회 · 전광판에서 상대 칸 두 번 클릭(상대는 모름)\n• 다음 날부터 5일 동안 상대의 수익이 손실로 뒤집힘 · 결과 화면에서 공개";
                    break;
                case HalveRules.Id:
                    summary = "• 적용: 실시간 매매 중 턴당 1회 · 전광판에서 상대 칸 두 번 클릭\n• 상대의 이번 턴 수익이 플러스면 50%로 감소(손실이면 그대로)";
                    break;
                case SnipeRules.Id:
                    summary = "• 적용: 실시간 매매 중 턴당 1회 · 전광판에서 상대 칸 두 번 클릭\n• 상대 주식(BANK 제외) 전부 강제 매도 + 5일 매수 금지";
                    break;
                case "DOWNTURN_EXPLORER":
                    summary = "• 적용: 모든 기업 (기업당 최대 10주)\n• 하락 전용 모드 · 수익·손실 2.5배 · 투자금 손실 -50% 시 강제 종료";
                    break;
                case LeverageRules.Id:
                    summary = "• 적용: 지정한 1개 기업 한정 (보유 중 1회)\n• 수익·손실 4배 · 투자금 손실 -60% 시 강제 종료";
                    break;
                default:
                    summary = StockRules.Description(id);
                    break;
            }
            return "현재 선택한 증강: " + StockRules.Name(id) + "\n" + summary;
        }

        private void SwitchTab(int idx)
        {
            if (detailContent) detailContent.gameObject.SetActive(idx == 0);
            if (editContent) editContent.gameObject.SetActive(idx == 1);
            for (int i = 0; i < tabButtons.Length; i++)
                UiKit.SetButton(tabButtons[i], i == 0 ? "상세 보기 / 효과" : "텍스트 · 그림 편집", true,
                    i == idx ? Palette.Accent : Palette.AccentSoft, i == idx ? Color.white : Palette.Accent);
        }

        private void SaveEdit()
        {
            if (string.IsNullOrEmpty(selectedId)) return;
            StockRules.SetNameOverride(selectedId, nameField.text);
            StockRules.SetCategoryOverride(selectedId, categoryField.text);
            StockRules.SetDescriptionOverride(selectedId, descField.text);
            if (!string.IsNullOrEmpty(imageField.text))
                AugmentArtwork.SetImageOverride(selectedId, imageField.text.Trim());
            RebuildAugmentList();
            SelectAugment(selectedId);
            SwitchTab(0);
        }

        private void ResetEdit()
        {
            if (string.IsNullOrEmpty(selectedId)) return;
            StockRules.ClearOverrides(selectedId);
            AugmentArtwork.ClearImageOverride(selectedId);
            RebuildAugmentList();
            SelectAugment(selectedId);
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            var cb = closeCallback; closeCallback = null;
            Destroy(gameObject);
            cb?.Invoke();
        }
    }
}
