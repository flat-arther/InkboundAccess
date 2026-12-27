#nullable enable
using System;
using System.Collections.Generic;

namespace NodeUI.Widgets
{
    /// <summary>
    /// A widget holding a value. Read it through <see cref="ValueGetter"/> to mirror game state, and write game
    /// state back from <see cref="ValueSetter"/>. User changes emit ValueChange Before (preventable) and After.
    /// </summary>
    public class ValueWidget<T> : Widget
    {
        public ValueWidget(string? id = null) : base(id) { }

        public T RawValue { get; set; } = default!;
        public Func<T>? ValueGetter { get; set; }
        public Action<T>? ValueSetter { get; set; }
        public Func<T, string>? FormatValue { get; set; }

        public virtual T GetRawValue() => ValueGetter != null ? ValueGetter() : RawValue;

        public override string GetValue()
        {
            if (FormatValue != null) return FormatValue(GetRawValue()) ?? "";
            if (Value.IsSet) return base.GetValue();
            return GetRawValue()?.ToString() ?? "";
        }

        /// <summary>Silent changes skip events, the setter and the enabled check.</summary>
        public virtual bool SetValue(T value, bool silent = false, bool announce = true)
        {
            var old = GetRawValue();
            if (EqualityComparer<T>.Default.Equals(old, value)) return false;
            if (!silent)
            {
                if (!IsEnabled() || IsHidden()) return false;
                var e = Emit(OnValueChange, new ValueChangeEvent { When = EventWhen.Before, OldValue = old, Value = value });
                if (e.Prevented || Destroyed) return false;
            }
            RawValue = value;
            if (silent) return true;
            ValueSetter?.Invoke(value);
            if (Destroyed) return true;
            Complete(OnValueChange, new ValueChangeEvent { When = EventWhen.After, OldValue = old, Value = value }, () =>
            {
                if (announce && HasFocus) Announce(CheckedState.HasValue ? SpeechElement.State : SpeechElement.Value);
            });
            return true;
        }
    }

    public class Checkbox : ValueWidget<bool>
    {
        public Checkbox(string? id = null) : base(id)
        {
            Role = "checkbox";
                RegisterAction(new UIAction
                {
                    Id = "Toggle", AllowRepeat = false, Description = "action.toggle",
                    Action = e => { e.Prevent(); Toggle(); },
                });
        }

        public override CheckState? CheckedState => IsChecked ? CheckState.Checked : CheckState.Unchecked;
        public bool IsChecked => GetRawValue();

        public override string GetValue()
        {
            if (FormatValue != null || Value.IsSet) return base.GetValue();
            return "";
        }

        public bool SetChecked(bool value, bool silent = false, bool announce = true) => SetValue(value, silent, announce);
        public bool Toggle() => SetChecked(!IsChecked);
    }

    /// <summary>Numeric value: Left/Right step, Page Up/Down page step, Home/End limits.</summary>
    public class Slider : ValueWidget<double>
    {
        private double _step = 1, _pageStep = 10;

        public Slider(string? id = null) : base(id)
        {
            Role = "slider";
            BindStep("Decrease", -1, false, "action.decrease");
            BindStep("Increase", 1, false, "action.increase");
            BindStep("PageDecrease", -1, true, "action.page_decrease");
            BindStep("PageIncrease", 1, true, "action.page_increase");
            RegisterAction(new UIAction
            {
                Id = "Minimum", Description = "action.minimum", Group = ActionGroups.Standard,
                Action = e => { e.Prevent(); SetValue(GetRange().Min); },
            });
            RegisterAction(new UIAction
            {
                Id = "Maximum", Description = "action.maximum", Group = ActionGroups.Standard,
                Action = e => { e.Prevent(); SetValue(GetRange().Max); },
            });
        }

        public double Min { get; set; }
        public double Max { get; set; } = 100;

        public double Step
        {
            get => _step;
            set => _step = Finite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        public double PageStep
        {
            get => _pageStep;
            set => _pageStep = Finite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
        }

        /// <summary>Live range, overriding Min and Max.</summary>
        public Func<(double Min, double Max)>? RangeGetter { get; set; }

        /// <summary>User changes move at most one step at a time.</summary>
        public bool OneStep { get; set; }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private void BindStep(string id, int direction, bool page, string description) => RegisterAction(new UIAction
        {
            Id = id, Description = description, Group = ActionGroups.Standard,
            Action = e => { e.Prevent(); Increment(direction, page); },
        });

        public (double Min, double Max) GetRange()
        {
            var range = RangeGetter != null ? RangeGetter() : (Min, Max);
            if (!Finite(range.Min) || !Finite(range.Max) || range.Min > range.Max)
                throw new InvalidOperationException($"Invalid slider range on {Id}");
            return range;
        }

        public override double GetRawValue()
        {
            var (min, max) = GetRange();
            return Math.Max(min, Math.Min(max, base.GetRawValue()));
        }

        public override bool SetValue(double value, bool silent = false, bool announce = true)
        {
            if (!Finite(value)) throw new ArgumentOutOfRangeException(nameof(value));
            var (min, max) = GetRange();
            value = Math.Max(min, Math.Min(max, value));
            if (OneStep && !silent)
            {
                var current = GetRawValue();
                value = Math.Max(current - Step, Math.Min(current + Step, value));
            }
            return base.SetValue(value, silent, announce);
        }

        public bool Increment(int direction = 1, bool page = false) =>
            SetValue(GetRawValue() + direction * (page ? PageStep : Step));

        public bool Decrement() => Increment(-1);
        public bool PageIncrement() => Increment(1, true);
        public bool PageDecrement() => Increment(-1, true);

        public void SetRange(double min, double max)
        {
            if (!Finite(min) || !Finite(max) || min > max) throw new ArgumentOutOfRangeException(nameof(min));
            Min = min;
            Max = max;
            SetValue(base.GetRawValue(), silent: true);
        }
    }
}
