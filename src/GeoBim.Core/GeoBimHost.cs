// geoBIM.app core (shared by the Rhino and Revit plugins)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;

namespace GeoBim.Core
{
    /// <summary>
    /// Who is using the core: the plugin sets its product name once when it loads, before any request
    /// (<see cref="Configure"/>). The core is compiled into each plugin's own assembly (linked source,
    /// GeoBim.Core.props), so the version is the plugin's version.
    /// </summary>
    public static class GeoBimHost
    {
        public const string DefaultServer = "https://viewer.geobim.app";

        static string _product = "Core";
        static string _settings = "the plugin's settings";

        /// <summary>Product name as it appears in User-Agents, e.g. "Rhino" or "Revit"</summary>
        public static string Product => _product;

        /// <summary>Where the user changes server and tokens, for messages, e.g. "GeoBIMSettings"</summary>
        public static string SettingsName => _settings;

        /// <summary>Sets the product name ("Rhino", "Revit"; letters and digits only) and the name of its settings</summary>
        public static void Configure(string product, string settingsName)
        {
            if (string.IsNullOrWhiteSpace(product)) throw new ArgumentException("product name required", nameof(product));
            _product = product.Trim();
            if (!string.IsNullOrWhiteSpace(settingsName)) _settings = settingsName.Trim();
        }

        /// <summary>The plugin's version (major.minor.patch) from the assembly the core is compiled into</summary>
        public static string Version => typeof(GeoBimHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

        /// <summary>User-Agent for geoBIM.app and Cesium ion, e.g. "geobim-rhino/0.3.1"</summary>
        public static string ApiUserAgent => "geobim-" + _product.ToLowerInvariant() + "/" + Version;

        /// <summary>User-Agent for public services (swisstopo, Nominatim): name, version, web site, nothing about the user</summary>
        public static string ServiceUserAgent => "geoBIM.app-" + _product + "/" + Version + " (+https://geobim.app)";
    }
}
