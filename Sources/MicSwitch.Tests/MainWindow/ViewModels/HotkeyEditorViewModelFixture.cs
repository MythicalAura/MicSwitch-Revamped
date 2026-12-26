using System;
using MicSwitch.MainWindow.Models;
using MicSwitch.MainWindow.ViewModels;
using Moq;
using NUnit.Framework;
using PoeShared.UI;
using Shouldly;

namespace MicSwitch.Tests.MainWindow.ViewModels
{
    /// <summary>
    ///     Tests for <see cref="HotkeyEditorViewModel"/> - the per-slot gesture editor: the
    ///     parse-failure fallback must reset every flag of the slot, not just the gesture fields.
    /// </summary>
    [TestFixture]
    public class HotkeyEditorViewModelFixture
    {
        [Test]
        public void ShouldResetAllFlagsWhenGestureParsingFails()
        {
            var converter = new Mock<IHotkeyConverter>();
            converter.Setup(x => x.ConvertFromString(It.IsAny<string>())).Throws(new FormatException("bad gesture"));
            var vm = new HotkeyEditorViewModel(converter.Object);

            // stale values from a previous load
            vm.SuppressKey = true;
            vm.IgnoreModifiers = true;

            vm.Load(new HotkeyConfig { Key = "garbage" });

            vm.Key.ShouldBe(HotkeyGesture.Empty);
            vm.AlternativeKey.ShouldBe(HotkeyGesture.Empty);
            // both flags fall back to the default-off values like the rest of the slot: a
            // partially parsed entry would otherwise keep whatever the editor had before
            vm.SuppressKey.ShouldBeFalse();
            vm.IgnoreModifiers.ShouldBeFalse();
        }
    }
}