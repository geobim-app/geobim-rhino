// geoBIM.app — shared core (Rhino and Revit plugins)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace GeoBim.Core
{
    /// <summary>
    /// The colours of the plugins' dialogs (#RRGGBB), light and dark: geoBIM.app's teal on calm greys. Revit's WPF
    /// theme and Rhino's Eto theme both draw from here, so the dialogs look the same in both plugins.
    /// </summary>
    public sealed class UiPalette
    {
        public string Surface, Card, Footer, Border, Text, Muted, Accent, AccentHover, AccentPressed, OnAccent, AccentSoft,
            Input, InputBorder, Button, ButtonHover, ButtonPressed,
            InfoBg, InfoFg, OkBg, OkFg, WarnBg, WarnFg, ErrBg, ErrFg,
            /// <summary>Status dots and failed steps (stronger than the callout text colours in the light theme)</summary>
            DotOk, DotWarn, DotErr;

        public static readonly UiPalette Light = new UiPalette
        {
            Surface = "#F3F5F7", Card = "#FFFFFF", Footer = "#EBEEF1", Border = "#DDE2E7", Text = "#1D2329", Muted = "#5D6873",
            Accent = "#1B7E6D", AccentHover = "#166A5C", AccentPressed = "#11554A", OnAccent = "#FFFFFF", AccentSoft = "#E3F3EF",
            Input = "#FFFFFF", InputBorder = "#C3CBD3", Button = "#FFFFFF", ButtonHover = "#F1F4F6", ButtonPressed = "#E4E9ED",
            InfoBg = "#E9F1FB", InfoFg = "#1C4E89", OkBg = "#E4F4EC", OkFg = "#17663A", WarnBg = "#FFF3E0", WarnFg = "#8A4600",
            ErrBg = "#FCEAEA", ErrFg = "#A1262B",
            DotOk = "#2E9E5B", DotWarn = "#E08A00", DotErr = "#D13438",
        };

        public static readonly UiPalette Dark = new UiPalette
        {
            Surface = "#1E2227", Card = "#282D33", Footer = "#191C20", Border = "#3A4149", Text = "#E7EAED", Muted = "#9BA6B1",
            Accent = "#2ECFB0", AccentHover = "#55DCC2", AccentPressed = "#27B79B", OnAccent = "#0C2621", AccentSoft = "#1C3B36",
            Input = "#22262B", InputBorder = "#4A525C", Button = "#323840", ButtonHover = "#3A414A", ButtonPressed = "#2B3036",
            InfoBg = "#1B2A3B", InfoFg = "#9CC7FF", OkBg = "#163126", OkFg = "#8BDDA8", WarnBg = "#3A2B14", WarnFg = "#FFC680",
            ErrBg = "#3C1F22", ErrFg = "#FFA3A6",
            DotOk = "#8BDDA8", DotWarn = "#FFC680", DotErr = "#FFA3A6",
        };

        public static UiPalette For(bool dark) => dark ? Dark : Light;
    }
}
