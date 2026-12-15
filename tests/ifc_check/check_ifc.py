# geoBIM.app — checks the IFC files written by tests/ifc_check (dotnet run there first)
#
#   python tests/ifc_check/check_ifc.py        (system Python with ifcopenshell 0.9)
#
# - Both files pass IfcOpenShell's schema validation (attribute counts and types, inverse rules, where rules).
# - rhino_like.ifc: Project → Site → elements, no building, no storeys, no materials (as before).
# - revit_like.ifc: Project → Site → Building → storeys; every element in its storey (unknown or none: the site);
#   doors, windows and MEP classes; tags; layer sets with shared IfcMaterial; property sets; GlobalIds unique.
# - revit_like.glb: a glTF 2.0 binary whose nodes carry the property sets as extras.
# Exit code 0 when everything passed.

import json
import os
import struct
import sys

import ifcopenshell
import ifcopenshell.validate

sys.stdout.reconfigure(encoding="utf-8")
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(os.path.dirname(HERE), "out", "ifc_check")
failed = 0


def check(ok, text, detail=""):
    global failed
    print(("ok   " if ok else "FAIL ") + text + (("  " + str(detail)) if detail != "" else ""))
    if not ok:
        failed += 1


def validate(f, name):
    logger = ifcopenshell.validate.json_logger()
    ifcopenshell.validate.validate(f, logger, express_rules=True)
    problems = [s for s in logger.statements if s.get("level", "error") in ("error", "ERROR")] or logger.statements
    check(not problems, name + ": schema validation", "" if not problems else problems[:3])


def container(f, el):
    rels = [r for r in f.by_type("IfcRelContainedInSpatialStructure") if el in r.RelatedElements]
    return rels[0].RelatingStructure if len(rels) == 1 else None


def psets(el):
    out = {}
    for rel in el.IsDefinedBy:
        if rel.is_a("IfcRelDefinesByProperties"):
            p = rel.RelatingPropertyDefinition
            out[p.Name] = {q.Name: q.NominalValue.wrappedValue for q in p.HasProperties}
    return out


def material(el):
    rels = [r for r in el.HasAssociations if r.is_a("IfcRelAssociatesMaterial")]
    return rels[0].RelatingMaterial if len(rels) == 1 else None


def rhino_like():
    f = ifcopenshell.open(os.path.join(OUT, "rhino_like.ifc"))
    validate(f, "rhino_like.ifc")
    check(not f.by_type("IfcBuilding") and not f.by_type("IfcBuildingStorey"), "rhino_like.ifc: no building, no storeys")
    site = f.by_type("IfcSite")[0]
    els = f.by_type("IfcElement")
    check(len(els) == 3 and all(container(f, e) == site for e in els), "rhino_like.ifc: 3 elements in the site")
    check(not f.by_type("IfcRelAssociatesMaterial"), "rhino_like.ifc: no materials")


def revit_like():
    f = ifcopenshell.open(os.path.join(OUT, "revit_like.ifc"))
    validate(f, "revit_like.ifc")

    site = f.by_type("IfcSite")[0]
    buildings = f.by_type("IfcBuilding")
    check(len(buildings) == 1 and buildings[0].Name == "Haus A", "building 'Haus A'", [b.Name for b in buildings])
    b = buildings[0]
    check(b.Decomposes and b.Decomposes[0].RelatingObject == site, "building aggregated under the site")
    storeys = f.by_type("IfcBuildingStorey")
    check([(s.Name, s.Elevation) for s in storeys] == [("EG", 0.0), ("OG 1", 3.2)],
          "storeys EG 0.0, OG 1 3.2 (duplicate key ignored)", [(s.Name, s.Elevation) for s in storeys])
    check(all(s.Decomposes and s.Decomposes[0].RelatingObject == b for s in storeys), "storeys aggregated under the building")
    og = [s for s in storeys if s.Name == "OG 1"][0]
    z = og.ObjectPlacement.RelativePlacement.Location.Coordinates[2]
    check(abs(z - 3.2) < 1e-9 and og.ObjectPlacement.PlacementRelTo == b.ObjectPlacement,
          "storey placement at its elevation, relative to the building", z)

    by_tag = {e.Tag: e for e in f.by_type("IfcElement")}
    check(len(by_tag) == 11, "11 elements with tags", sorted(by_tag))
    expected_class = {"350001": "IfcWall", "350003": "IfcSlab", "350004": "IfcDoor", "350005": "IfcWindow",
                      "350006": "IfcDuctSegment", "350007": "IfcPipeSegment", "350008": "IfcLightFixture",
                      "350009": "IfcTransportElement", "350010": "IfcBuildingElementProxy", "350011": "IfcSanitaryTerminal"}
    wrong = {t: by_tag[t].is_a() for t, c in expected_class.items() if t not in by_tag or by_tag[t].is_a() != c}
    check(not wrong, "IFC classes as given (doors, windows, MEP)", wrong)
    check(by_tag["350004"].PredefinedType == "NOTDEFINED" and by_tag["350004"].OperationType == "NOTDEFINED",
          "door: PredefinedType and OperationType NOTDEFINED")

    eg = [s for s in storeys if s.Name == "EG"][0]
    where = {t: (container(f, e).Name if container(f, e) else None) for t, e in by_tag.items()}
    expected_where = {"350001": "EG", "350002": "OG 1", "350003": "OG 1", "350004": "EG", "350005": "OG 1",
                      "350006": "OG 1", "350007": "EG", "350008": "OG 1", "350009": "EG",
                      "350010": site.Name, "350011": site.Name}
    check(where == expected_where, "each element in its storey; none or unknown → site", where)
    check(container(f, by_tag["350001"]) == eg, "wall 350001 contained in EG")

    # Materials
    w1, w2 = material(by_tag["350001"]), material(by_tag["350002"])
    check(w1 is not None and w1.is_a("IfcMaterialLayerSet") and w1 == w2,
          "both walls share one IfcMaterialLayerSet", w1)
    if w1 is not None and w1.is_a("IfcMaterialLayerSet"):
        layers = [(l.Material.Name, round(l.LayerThickness, 4), l.Category) for l in w1.MaterialLayers]
        check(layers == [("Putz", 0.015, "Finish"), ("Mauerwerk", 0.335, "Masonry"), ("Putz", 0.015, "Finish")],
              "layer build-up Putz/Mauerwerk/Putz with thickness and category", layers)
        check(w1.MaterialLayers[0].Material == w1.MaterialLayers[2].Material, "both 'Putz' layers share one IfcMaterial")
        check(w1.LayerSetName == "Außenwand 36,5", "layer set name with umlaut and comma", w1.LayerSetName)
    slab = material(by_tag["350003"])
    check(slab is not None and slab.is_a("IfcMaterial") and slab.Name == "Beton C30/37" and slab.Category == "Concrete",
          "slab: IfcMaterial 'Beton C30/37', category Concrete", slab)
    check(material(by_tag["350005"]) is None, "window without material: no association")
    names = [m.Name for m in f.by_type("IfcMaterial")]
    check(sorted(names) == sorted(set(names)), "every IfcMaterial name once", names)

    # Property sets and ids
    p = psets(by_tag["350002"])
    check(p.get("Pset_Revit", {}).get("ElementId") == "350002" and p.get("Pset_RevitType", {}).get("Typname"),
          "Pset_Revit and Pset_RevitType on the element", p)
    gids = [e.GlobalId for e in f.by_type("IfcRoot")]
    check(len(gids) == len(set(gids)), "GlobalIds unique", len(gids))


def glb():
    path = os.path.join(OUT, "revit_like.glb")
    with open(path, "rb") as fh:
        data = fh.read()
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    check(magic == b"glTF" and version == 2 and length == len(data), "revit_like.glb: glTF 2.0 binary", (magic, version))
    jlen, jtype = struct.unpack_from("<I4s", data, 12)
    gltf = json.loads(data[20:20 + jlen].decode("utf-8"))
    nodes = [n for n in gltf["nodes"] if "mesh" in n]
    check(len(nodes) == 11, "11 mesh nodes", len(nodes))
    ex = nodes[0].get("extras", {})
    check(ex.get("ElementId") == "350001" and ex.get("Typname") and ex.get("Category") == "IfcWall",
          "property sets as node extras (all sets, first value wins)", ex)


rhino_like()
revit_like()
glb()
print("all IFC checks passed" if failed == 0 else "%d IFC check(s) failed" % failed)
sys.exit(1 if failed else 0)
