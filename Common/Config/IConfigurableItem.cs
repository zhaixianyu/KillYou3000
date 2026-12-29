using System;
using System.Collections.Generic;

namespace KillYou3000.Common.Config
{
    /// <summary>
    /// 可配置物品接口，允许物品通过统一 UI 修改配置
    /// </summary>
    public interface IConfigurableItem
    {
        /// <summary>物品配置面板标题（已本地化）</summary>
        string ConfigTitle { get; }

        /// <summary>获取所有配置字段</summary>
        List<ConfigField> GetConfigFields();

        /// <summary>配置改变时的回调（用于多人游戏同步）</summary>
        void OnConfigChanged();
    }

    /// <summary>
    /// 配置字段定义
    /// </summary>
    public class ConfigField
    {
        /// <summary>字段标签（已本地化的显示文本）</summary>
        public string Label;

        /// <summary>字段唯一标识（用于网络同步/调试）</summary>
        public string Key;

        /// <summary>字段类型（double/int/bool）</summary>
        public ConfigFieldType FieldType;

        /// <summary>当前值</summary>
        public object Value;

        /// <summary>允许的最小值（包含）</summary>
        public double Min = double.NegativeInfinity;

        /// <summary>允许的最大值（包含）</summary>
        public double Max = double.PositiveInfinity;

        /// <summary>数值步进（▲▼ 按钮与 ↑↓ 方向键）</summary>
        public double Step = 1d;

        /// <summary>值改变时的回调</summary>
        public Action<object> OnChange;

        /// <summary>把任意数值夹到本字段的合法区间内。</summary>
        public double Clamp(double value)
        {
            if (!double.IsFinite(value)) return Min;
            return Math.Clamp(value, Min, Max);
        }
    }

    /// <summary>
    /// 配置字段类型
    /// </summary>
    public enum ConfigFieldType
    {
        Double,
        Int,
        Bool
    }
}
