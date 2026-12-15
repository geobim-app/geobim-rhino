// geoBIM.app — checks of the shared IFC and GLB writers (see ifc_check.csproj)
// © 2026 Christof Lorenz
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using GeoBim.Core;

static class Program
{
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path);

    /// <summary>A small box-like mesh at x offset o (5 vertices, 3 triangles), as in golden_rhino.ifc</summary>
    static void Box(IfcElementData e, double o, double z = 0)
    {
        e.Mesh.Coordinates.AddRange(new double[] { o, 0, z, o + 1, 0, z, o + 1, 1, z, o, 1, z, o, 0, z + 1 });
        e.Mesh.Triangles.AddRange(new[] { 0, 1, 2, 0, 2, 3, 0, 1, 4 });
    }

    /// <summary>The model of golden_rhino.ifc, built as ModelExport does now (Pset_Rhino, Pset_RhinoUserText)</summary>
    static IfcModelData RhinoLike()
    {
        var m = new IfcModelData
        {
            ProjectName = "Golden", SiteName = "Golden", Application = "geoBIM.app Rhino plugin",
            ApplicationId = "geobim-rhino", OriginatingSystem = "Rhino 8", ApplicationVersion = "0.3.1",
            ProjectId = new Guid("11111111-2222-3333-4444-555555555555"),
            GeoRef = GeoRefKind.MapConversion, CrsName = "EPSG:2056", Eastings = 2755000, Northings = 1206000,
            OrthogonalHeight = 500, XAxisAbscissa = 0.9998, XAxisOrdinate = 0.02,
        };
        for (int k = 0; k < 3; k++)
        {
            var e = new IfcElementData
            {
                Id = new Guid("aaaaaaaa-0000-0000-0000-00000000000" + k), IfcClass = k == 0 ? "IfcWall" : k == 1 ? "Slab" : "IfcBuildingElementProxy",
                Name = "Box " + k, ObjectType = "Brep", Layer = k == 2 ? "" : "Layer " + k, R = 0.1 * k, G = 0.5, B = 0.9, Transparency = k == 1 ? 0.3 : 0,
            };
            Box(e, k * 2);
            var rhino = e.Pset("Pset_Rhino");
            rhino.Add(new KeyValuePair<string, string>("Layer", e.Layer));
            rhino.Add(new KeyValuePair<string, string>("ObjectId", e.Id.ToString()));
            var userText = e.Pset("Pset_RhinoUserText");   // empty for k != 1: no property set written
            if (k == 1) userText.Add(new KeyValuePair<string, string>("Fläche 'x'", "12,5 m²"));
            m.Elements.Add(e);
        }
        return m;
    }

    /// <summary>A model as the Revit plugin will hand it over: storeys, classes from categories, tags, materials</summary>
    static IfcModelData RevitLike()
    {
        var m = new IfcModelData
        {
            ProjectName = "Revit sample", SiteName = "Site", BuildingName = "Haus A", Application = "geoBIM.app Revit plugin",
            ApplicationId = "geobim-revit", OriginatingSystem = "Autodesk Revit 2026", ApplicationVersion = "0.1.0",
            ProjectId = new Guid("22222222-3333-4444-5555-666666666666"),
            GeoRef = GeoRefKind.MapConversion, CrsName = "EPSG:2056", VerticalDatum = "LN02",
            Eastings = 2683110.25, Northings = 1247930.10, OrthogonalHeight = 408.5,
        };
        m.Storeys.Add(new IfcStoreyData { Key = "311", Name = "EG", Elevation = 0 });
        m.Storeys.Add(new IfcStoreyData { Key = "694", Name = "OG 1", Elevation = 3.2 });
        m.Storeys.Add(new IfcStoreyData { Key = "311", Name = "duplicate key, ignored", Elevation = 9 });

        var wallBuildup = new IfcMaterialData { Name = "Außenwand 36,5" };
        wallBuildup.Layers.Add(new IfcMaterialLayerData { Material = "Putz", Thickness = 0.015, Category = "Finish" });
        wallBuildup.Layers.Add(new IfcMaterialLayerData { Material = "Mauerwerk", Thickness = 0.335, Category = "Masonry" });
        wallBuildup.Layers.Add(new IfcMaterialLayerData { Material = "Putz", Thickness = 0.015, Category = "Finish" });

        var items = new (string Cls, string Name, string Storey, string Tag, IfcMaterialData Mat)[]
        {
            ("IfcWall", "Basiswand: Außenwand 36,5", "311", "350001", wallBuildup),
            ("IfcWall", "Basiswand: Außenwand 36,5", "694", "350002", wallBuildup),
            ("IfcSlab", "Geschossdecke: STB 20", "694", "350003", new IfcMaterialData { Name = "Beton C30/37", Category = "Concrete" }),
            ("IfcDoor", "Tür 1-flg: 0915 x 2134", "311", "350004", new IfcMaterialData { Name = "Holz" }),
            ("IfcWindow", "Fenster 1-flg: 1000 x 1400", "694", "350005", null),
            ("IfcDuctSegment", "Rechteckiger Kanal", "694", "350006", null),
            ("IfcPipeSegment", "Rohr", "311", "350007", null),
            ("IfcLightFixture", "Leuchte", "694", "350008", null),
            ("IfcTransportElement", "Aufzug", "311", "350009", null),
            ("IfcBuildingElementProxy", "Topographie", null, "350010", null),     // no storey: contained in the site
            ("IfcSanitaryTerminal", "WC", "999", "350011", null),                 // unknown storey: the site
        };
        int k = 0;
        foreach (var it in items)
        {
            var e = new IfcElementData
            {
                Id = IfcWriter.DerivedGuid("revit-unique-id-" + it.Tag), IfcClass = it.Cls, Name = it.Name,
                ObjectType = it.Name, Tag = it.Tag, Storey = it.Storey, Material = it.Mat, R = 0.7, G = 0.7, B = 0.7,
            };
            Box(e, k * 2, it.Storey == "694" ? 3.2 : 0);
            var revit = e.Pset("Pset_Revit");
            revit.Add(new KeyValuePair<string, string>("Category", it.Cls));
            revit.Add(new KeyValuePair<string, string>("ElementId", it.Tag));
            e.Pset("Pset_RevitType").Add(new KeyValuePair<string, string>("Typname", it.Name));
            m.Elements.Add(e);
            k++;
        }
        return m;
    }

    /// <summary>The file without what changes on every run: FILE_NAME's time stamp, IfcOwnerHistory's creation date</summary>
    static string Normalize(string ifc)
    {
        ifc = ifc.Replace("\r\n", "\n");
        ifc = Regex.Replace(ifc, @"FILE_NAME\('([^']*)','[^']*'", "FILE_NAME('$1','<time>'");
        ifc = Regex.Replace(ifc, @"(IFCOWNERHISTORY\([^;]*,)\d+\);", "$1<time>);");
        return ifc;
    }

    static int Main()
    {
        int failed = 0;
        string repo = Path.GetFullPath(Path.Combine(Here(), "..", ".."));
        string outDir = Path.Combine(repo, "tests", "out", "ifc_check");
        Directory.CreateDirectory(outDir);

        // 1. Rhino output unchanged
        string rhinoPath = Path.Combine(outDir, "rhino_like.ifc");
        IfcWriter.Write(RhinoLike(), rhinoPath);
        // same file name as the golden one, so FILE_NAME matches
        string now = Normalize(File.ReadAllText(rhinoPath)).Replace("FILE_NAME('rhino_like.ifc'", "FILE_NAME('golden_rhino.ifc'");
        string golden = Normalize(File.ReadAllText(Path.Combine(Here(), "golden_rhino.ifc")));
        if (now == golden) Console.WriteLine("ok   Rhino-like model gives golden_rhino.ifc (timestamps ignored)");
        else
        {
            failed++;
            var a = now.Split('\n'); var b = golden.Split('\n');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                string x = i < a.Length ? a[i] : "<end>", y = i < b.Length ? b[i] : "<end>";
                if (x == y) continue;
                Console.WriteLine($"FAIL Rhino-like model differs from golden_rhino.ifc at line {i + 1}:\n  now:    {x}\n  golden: {y}");
                break;
            }
        }

        // 2. Revit-like model for check_ifc.py
        var revit = RevitLike();
        IfcWriter.Write(revit, Path.Combine(outDir, "revit_like.ifc"));
        Console.WriteLine("ok   written " + Path.Combine(outDir, "revit_like.ifc"));
        GlbWriter.Write(revit, Path.Combine(outDir, "revit_like.glb"));
        Console.WriteLine("ok   written " + Path.Combine(outDir, "revit_like.glb"));

        Console.WriteLine(failed == 0 ? "C# checks passed — now run: python tests/ifc_check/check_ifc.py" : failed + " C# check(s) failed");
        return failed == 0 ? 0 : 1;
    }
}
