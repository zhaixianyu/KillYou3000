using System;
using KillYou3000.Common.Config;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameContent;
using Terraria.GameContent.UI.Elements;
using Terraria.UI;

namespace KillYou3000.UI
{
    /// <summary>
    /// 简易数字输入框。只接受数字、小数点和负号，回车/ESC/点击外部提交并失焦。
    /// </summary>
    public class UiTextInput : UIPanel
    {
        public string Text = "";

        public event Action<string> OnTextChange;

        /// <summary>失焦时把文本格式化回合法值（例如夹到字段区间内）。返回 null 表示不处理。</summary>
        public Func<string, string> NormalizeOnCommit;

        private bool _isActive;
        private int _cursorTimer;

        public UiTextInput()
        {
            SetPadding(0);
            BackgroundColor = new Color(30, 30, 40);
            BorderColor = Color.Gray;
        }

        public override void LeftClick(UIMouseEvent evt)
        {
            _isActive = true;
            _cursorTimer = 0;
        }

        /// <summary>设置文本；<paramref name="notify"/> 为 false 时不会触发 <see cref="OnTextChange"/>。</summary>
        public void SetText(string text, bool notify = true)
        {
            if (Text == text) return;

            Text = text;
            if (notify) OnTextChange?.Invoke(text);
        }

        /// <summary>失焦并恢复激活期间设置的全局输入状态（Main.blockInput / mouseInterface），
        /// 否则输入框关闭后游戏键盘/鼠标输入会被永久拦截。</summary>
        public void LoseFocus()
        {
            if (!_isActive) return;

            _isActive = false;
            _cursorTimer = 0;
            Main.blockInput = false;
            Main.player[Main.myPlayer].mouseInterface = false;

            string normalized = NormalizeOnCommit?.Invoke(Text);
            if (!string.IsNullOrEmpty(normalized) && normalized != Text)
                SetText(normalized, notify: false);
        }

        public override void Update(GameTime gameTime)
        {
            base.Update(gameTime);

            if (!_isActive) return;

            // 阻止游戏处理输入
            Main.blockInput = true;
            Main.player[Main.myPlayer].mouseInterface = true;

            HandleKeyboardInput();
        }

        private void HandleKeyboardInput()
        {
            // 退格
            if (IsNewKeyPress(Keys.Back) && Text.Length > 0)
                SetText(Text[..^1]);

            // 小数点
            if (IsNewKeyPress(Keys.OemPeriod) && !Text.Contains('.'))
                SetText(Text + ".");

            // 负号（只允许出现在首位）
            if (IsNewKeyPress(Keys.OemMinus) && Text.Length == 0)
                SetText("-");

            // 主键盘数字
            for (int i = 0; i <= 9; i++)
            {
                if (IsNewKeyPress(Keys.D0 + i))
                    SetText(Text + i);
            }

            // 小键盘数字
            for (int i = 0; i <= 9; i++)
            {
                if (IsNewKeyPress(Keys.NumPad0 + i))
                    SetText(Text + i);
            }

            // 回车/ESC 提交
            if (IsNewKeyPress(Keys.Enter) || IsNewKeyPress(Keys.Escape))
                LoseFocus();
        }

        private static bool IsNewKeyPress(Keys key)
            => Main.keyState.IsKeyDown(key) && !Main.oldKeyState.IsKeyDown(key);

        protected override void DrawSelf(Microsoft.Xna.Framework.Graphics.SpriteBatch spriteBatch)
        {
            base.DrawSelf(spriteBatch);

            Vector2 pos = GetDimensions().Position();
            pos.X += 10;
            pos.Y += 8;
            Utils.DrawBorderString(spriteBatch, Text, pos, Color.White, 0.8f);

            if (!_isActive) return;

            // 光标闪烁
            _cursorTimer++;
            if (_cursorTimer % 40 < 20 && FontAssets.MouseText?.Value != null)
            {
                Vector2 textSize = FontAssets.MouseText.Value.MeasureString(Text);
                Utils.DrawBorderString(spriteBatch, "|", new Vector2(pos.X + textSize.X + 2, pos.Y), Color.White, 0.8f);
            }

            // 点击输入框外部时失焦
            if (!IsMouseHovering && Main.mouseLeft)
                LoseFocus();
        }
    }
}
