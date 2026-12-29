using System;
using System.Collections.Generic;
using KillYou3000.Common.Config;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.Localization;
using Terraria.UI;

namespace KillYou3000.UI
{
    /// <summary>
    /// 通用的物品配置面板：根据 <see cref="IConfigurableItem.GetConfigFields"/> 动态生成行，
    /// 数值在写入前会按 <see cref="ConfigField.Min"/> / <see cref="ConfigField.Max"/> 夹取。
    /// </summary>
    public class LifePercentConfigUi : UIState
    {
        private const float RowHeight = 40f;
        private const float FirstRowTop = 50f;

        private UIPanel _configPanel;
        private UIText _titleText;
        private UIText _closeButton;
        private readonly List<UIElement> _rows = new();

        public IConfigurableItem CurrentItem { get; private set; }

        public override void OnInitialize()
        {
            _configPanel = new UIPanel();
            _configPanel.Width.Set(440, 0);
            _configPanel.Height.Set(200, 0);
            _configPanel.HAlign = _configPanel.VAlign = 0.5f;
            _configPanel.BackgroundColor = new Color(33, 43, 79) * 0.9f;
            Append(_configPanel);

            _titleText = new UIText("", 0.8f);
            _titleText.HAlign = 0.5f;
            _titleText.Top.Set(10, 0);
            _configPanel.Append(_titleText);

            _closeButton = new UIText(Language.GetTextValue("Mods.KillYou3000.UI.SaveAndClose"));
            _closeButton.HAlign = 0.5f;
            _closeButton.OnLeftClick += (_, _) =>
            {
                LifePercentUISystem.HideUI();
                SoundEngine.PlaySound(SoundID.MenuClose);
            };
            _configPanel.Append(_closeButton);
        }

        public void SetItem(IConfigurableItem item)
        {
            CurrentItem = item;
            if (item == null) return;

            _titleText.SetText(item.ConfigTitle);

            ClearRows();

            List<ConfigField> fields = item.GetConfigFields();
            for (int i = 0; i < fields.Count; i++)
                BuildRow(fields[i], FirstRowTop + i * RowHeight);

            float bottom = FirstRowTop + fields.Count * RowHeight;
            _configPanel.Height.Set(bottom + 60f, 0);
            _closeButton.Top.Set(bottom + 5f, 0);
        }

        /// <summary>失焦所有输入框并恢复它们修改的全局输入状态（关闭 UI 时调用）。</summary>
        public void DeactivateAllInputs()
        {
            foreach (UIElement row in _rows)
            {
                if (row is UiTextInput input) input.LoseFocus();
            }
        }

        private void ClearRows()
        {
            foreach (UIElement row in _rows)
                row.Remove();

            _rows.Clear();
        }

        private void BuildRow(ConfigField field, float top)
        {
            var label = new UIText(field.Label);
            label.Left.Set(20, 0);
            label.Top.Set(top, 0);
            _configPanel.Append(label);
            _rows.Add(label);

            var input = new UiTextInput();
            input.Width.Set(90, 0);
            input.Height.Set(30, 0);
            input.Left.Set(200, 0);
            input.Top.Set(top - 5, 0);
            input.OnTextChange += text => Apply(field, text);
            input.NormalizeOnCommit = text => FormatClamped(field, text);
            _configPanel.Append(input);
            _rows.Add(input);

            if (field.FieldType != ConfigFieldType.Bool)
            {
                var upButton = new UIText("▲");
                upButton.Left.Set(305, 0);
                upButton.Top.Set(top, 0);
                upButton.OnLeftClick += (_, _) => StepBy(input, field, +1);
                _configPanel.Append(upButton);
                _rows.Add(upButton);

                var downButton = new UIText("▼");
                downButton.Left.Set(335, 0);
                downButton.Top.Set(top, 0);
                downButton.OnLeftClick += (_, _) => StepBy(input, field, -1);
                _configPanel.Append(downButton);
                _rows.Add(downButton);
            }

            input.SetText(FormatClamped(field, field.Value?.ToString() ?? ""), notify: false);
        }

        private static void StepBy(UiTextInput input, ConfigField field, int direction)
        {
            double current = double.TryParse(input.Text, out double parsed) ? parsed : 0d;
            double next = field.Clamp(current + direction * field.Step);

            input.SetText(FormatClamped(field, next.ToString()), notify: true);
        }

        private void Apply(ConfigField field, string text)
        {
            if (!TryParse(field, text, out object parsed)) return;

            field.OnChange?.Invoke(parsed);
            CurrentItem?.OnConfigChanged();
        }

        private static bool TryParse(ConfigField field, string text, out object parsed)
        {
            parsed = null;

            switch (field.FieldType)
            {
                case ConfigFieldType.Int:
                    if (!double.TryParse(text, out double intValue)) return false;
                    parsed = (int)field.Clamp(intValue);
                    return true;

                case ConfigFieldType.Double:
                    if (!double.TryParse(text, out double doubleValue)) return false;
                    parsed = field.Clamp(doubleValue);
                    return true;

                case ConfigFieldType.Bool:
                    if (!bool.TryParse(text, out bool boolValue)) return false;
                    parsed = boolValue;
                    return true;

                default:
                    return false;
            }
        }

        private static string FormatClamped(ConfigField field, string text)
        {
            if (field.FieldType == ConfigFieldType.Bool) return text;

            if (!double.TryParse(text, out double value))
                return field.Value?.ToString() ?? "";

            double clamped = field.Clamp(value);
            return field.FieldType == ConfigFieldType.Int
                ? ((int)clamped).ToString()
                : clamped.ToString();
        }
    }
}
