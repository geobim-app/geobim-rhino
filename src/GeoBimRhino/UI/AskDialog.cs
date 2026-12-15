// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Eto.Forms;

namespace GeoBimRhino.UI
{
    /// <summary>A question or message in the theme: a callout and one or two buttons (the main one last)</summary>
    public class AskDialog : Dialog<bool>
    {
        /// <param name="cancel">The other button's label; null for a message with one button</param>
        public AskDialog(string icon, string title, Theme.Kind kind, string text, string ok, string cancel = "Cancel")
        {
            var okButton = Theme.Primary(ok);
            okButton.Click += (o, e) => Close(true);
            Theme.FlatButton[] buttons;
            if (cancel != null)
            {
                var c = Theme.Secondary(cancel);
                c.Click += (o, e) => Close(false);
                buttons = new[] { c, okButton };
            }
            else buttons = new[] { okButton };
            Theme.Layout(this, icon, title, null, Theme.Spaced(new Theme.Callout(kind, text)), null, buttons);
        }
    }
}
