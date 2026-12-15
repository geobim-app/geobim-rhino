// geoBIM.app for Rhino
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using Eto.Forms;

namespace GeoBimRhino.UI
{
    /// <summary>
    /// Upload to geoBIM.app, the question before it, as in geoBIM.app for Revit (its UI/UploadWindow.cs): the model's
    /// name, IFC or GLB, and whether it replaces the model this document uploaded before in that format. The dialog
    /// never touches the document; the command reads what it shows and does the upload.
    /// </summary>
    public class UploadDialog : Dialog<bool>
    {
        /// <summary>What the command read from the document</summary>
        public class State
        {
            public string Server;
            public string Name;
            public bool Glb;
            public string IfcSlug, GlbSlug;   // the models this document replaces on this server, null = none yet
            /// <summary>What goes along, e.g. "the 12 selected objects"</summary>
            public string Scope;
            /// <summary>Where the model lies (GeoLocation.Position)</summary>
            public string Position;
            /// <summary>Why the format cannot be placed (GeoLocation.Problem), null = it can</summary>
            public string GeoProblemIfc, GeoProblemGlb;
            /// <summary>A note on the position that does not stop the upload (map origin and Rhino's Location apart), or null</summary>
            public string PositionNote;
        }

        readonly State _st;
        readonly Theme.Input _name = new Theme.Input();
        readonly Theme.Choice _ifc = new Theme.Choice(Theme.GlyphCube, "IFC", "Classes, layers and properties. geoBIM.app turns it into 3D Tiles.");
        readonly Theme.Choice _glb = new Theme.Choice("\uE7F8", "GLB", "Geometry and materials, shown as they are.");
        readonly Theme.Choice _replace = new Theme.Choice("\uE895", "Replace the earlier model", "Same link, new content.");
        readonly Theme.Choice _new = new Theme.Choice("\uE710", "New model", "The earlier one stays as it is.");
        readonly Theme.ChoiceGroup _format, _model;
        readonly Control _modelChoices;
        readonly Theme.Callout _firstTime = new Theme.Callout();
        readonly Theme.Callout _position = new Theme.Callout();
        readonly Theme.FlatButton _ok = Theme.Primary("Upload");
        bool _modelTouched;   // the user chose replace/new: a format change keeps that choice only when it can

        public string ModelName { get; private set; }
        public bool Glb { get; private set; }
        /// <summary>The slug to replace, null = a new model</summary>
        public string Replace { get; private set; }

        public UploadDialog(State state)
        {
            _st = state;
            _format = new Theme.ChoiceGroup(_ifc, _glb);
            _model = new Theme.ChoiceGroup(_replace, _new);
            _modelChoices = _model.View(true);
            string host = Uri.TryCreate(state.Server, UriKind.Absolute, out var u) ? u.Host : state.Server;

            var body = Theme.Stack(
                Theme.Card(null,
                    Theme.Field("Name in geoBIM.app", _name),
                    Theme.Field("Format", _format.View(true), null, 0)),
                Theme.Card("On the server", _modelChoices, _firstTime),
                Theme.Spaced(_position));

            var cancel = Theme.Secondary("Cancel");
            cancel.Click += (o, e) => Close(false);
            Theme.Layout(this, "geobim", "Upload to geoBIM.app",
                $"To {host}: {state.Scope}. Hide or deselect what should not go along.", body, null, cancel, _ok);

            _ok.Click += (o, e) => Accept();
            _name.Text = state.Name;
            _format.Select(state.Glb ? 1 : 0);
            ShowModel();
            _format.Changed += (o, e) => ShowModel();
            _model.Changed += (o, e) => _modelTouched = true;
            Shown += (o, e) => { _name.Field.Focus(); (_name.Field as TextBox)?.SelectAll(); };
        }

        bool GlbChosen => _format.Index == 1;
        string Previous => GlbChosen ? _st.GlbSlug : _st.IfcSlug;

        /// <summary>Replace or new for the format chosen (each format has its own model on the server), and the position</summary>
        void ShowModel()
        {
            string problem = GlbChosen ? _st.GeoProblemGlb : _st.GeoProblemIfc;
            if (problem != null) _position.Set(Theme.Kind.Warning, problem);
            else if (_st.PositionNote != null) _position.Set(Theme.Kind.Warning, "Position: " + _st.Position + " " + _st.PositionNote);
            else _position.Set(Theme.Kind.Success, "Position: " + _st.Position);
            _ok.Label = problem != null ? "Upload anyway" : "Upload";

            string prev = Previous;
            bool had = prev != null;
            _modelChoices.Visible = had;
            if (had)
            {
                _replace.SetText(null, $"“{prev}”: same link, new content.");
                _firstTime.Set(Theme.Kind.Info, null);
                bool keep = _modelTouched && _new.Checked;
                bool touched = _modelTouched;
                _model.Select(keep ? _new : _replace);
                _modelTouched = touched;
            }
            else
                _firstTime.Set(Theme.Kind.Info, $"This document has not been uploaded as {(GlbChosen ? "GLB" : "IFC")} to this server yet: it becomes a new model.");
            Theme.Refit(this);
        }

        void Accept()
        {
            string name = _name.Text.Trim();
            if (name.Length == 0) { _name.Field.Focus(); return; }
            ModelName = name;
            Glb = GlbChosen;
            Replace = Previous != null && _replace.Checked ? Previous : null;
            Close(true);
        }
    }
}
