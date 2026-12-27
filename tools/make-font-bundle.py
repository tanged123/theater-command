#!/usr/bin/env python3
"""Packs the two window fonts into UI/Fonts/fonts.bundle, a Unity asset bundle.

IMGUI can only draw with a Font asset. A Font made at run time from a file path has no glyphs for
it (TextMesh Pro can use one, IMGUI can't), so the .ttf files have to be Font assets already.

    python3 tools/make-font-bundle.py <template>

<template> is any asset bundle, or a DLL that holds one, made with the game's Unity version and
with type trees. Only its header and its descriptions of Unity's own types are used, none of its
content. Run it again when the game moves to another Unity version. Needs: pip install UnityPy fonttools
"""
import copy
import pathlib
import sys

import UnityPy
from fontTools.ttLib import TTFont
from UnityPy.helpers.Tpk import get_typetree_node

FONTS = pathlib.Path(__file__).resolve().parent.parent / "UI" / "Fonts"
NAMES = ["Michroma-Regular", "TheaterText"]
CAB = "CAB-7468656174657220636f6d6d616e6420"
TEXTURE, MATERIAL, FONT, BUNDLE = 28, 21, 128, 142
FONT_HASH = bytes.fromhex("6a15532222689268bc8a148f4e84e7ab")  # of Font in Unity 6000.3
TEXT_SHADER = 10101  # "GUI/Text Shader" in Unity's default resources
SIZE = 16.0


def find_bundle(path):
    data = pathlib.Path(path).read_bytes()
    start = data.find(b"UnityFS\0")
    engine = data.index(b"\0", start + 12) + 1
    size_at = data.index(b"\0", engine) + 1
    return UnityPy.load(data[start:start + int.from_bytes(data[size_at:size_at + 8], "big")]).file


def pointer(path_id, file_id=0):
    return {"m_FileID": file_id, "m_PathID": path_id}


def main():
    bundle = find_bundle(sys.argv[1])
    assets = next(f for f in bundle.files.values() if hasattr(f, "types") and f._enable_type_tree)
    types = {t.class_id: t for t in assets.types if t.class_id in (TEXTURE, MATERIAL, BUNDLE)}
    font_type = copy.copy(types[TEXTURE])
    font_type.class_id, font_type.old_type_hash = FONT, FONT_HASH
    font_type.node = get_typetree_node(FONT, assets.version)
    types[FONT] = font_type
    stack = [font_type.node]
    while stack:
        node = stack.pop()
        node.m_TypeFlags = node.m_TypeFlags or 0
        node.m_RefTypeHash = node.m_RefTypeHash or 0
        stack.extend(node.m_Children)
    order = [TEXTURE, MATERIAL, FONT, BUNDLE]
    assets.types = [types[c] for c in order]
    for kind in assets.types:
        kind.type_dependencies = ()

    template = {o.class_id: o for o in assets.objects.values() if o.class_id in (TEXTURE, MATERIAL, BUNDLE)}
    template[FONT] = template[TEXTURE]
    assets.externals = [e for e in assets.externals if e.path.lower() == "library/unity default resources"]
    assert len(assets.externals) == 1, "the template must refer to Unity's default resources"
    assets.script_types, assets.ref_types, assets.objects = [], [], {}

    def add(path_id, class_id, tree):
        item = copy.copy(template[class_id])
        item.path_id, item.class_id, item.type_id = path_id, class_id, order.index(class_id)
        item.serialized_type, item.data = types[class_id], None
        item.save_typetree(tree, nodes=types[class_id].node)
        assets.objects[path_id] = item

    preload, container = [], []
    for i, name in enumerate(NAMES):
        texture, material, font = 10 + (i * 10), 11 + (i * 10), 12 + (i * 10)
        path = FONTS / (name + ".ttf")
        info = TTFont(path)
        unit = SIZE / info["head"].unitsPerEm
        rise, fall, gap = info["hhea"].ascent * unit, info["hhea"].descent * unit, info["hhea"].lineGap * unit
        add(texture, TEXTURE, {
            "m_Name": "Font Texture", "m_ForcedFallbackFormat": 4, "m_DownscaleFallback": False,
            "m_IsAlphaChannelOptional": False, "m_Width": 0, "m_Height": 0, "m_CompleteImageSize": 0,
            "m_MipsStripped": 0, "m_TextureFormat": 4, "m_MipCount": 1, "m_IsReadable": False,
            "m_IsPreProcessed": False, "m_IgnoreMipmapLimit": False, "m_MipmapLimitGroupName": "",
            "m_StreamingMipmaps": False, "m_StreamingMipmapsPriority": 0, "m_ImageCount": 1, "m_TextureDimension": 2,
            "m_TextureSettings": {"m_FilterMode": 1, "m_Aniso": 1, "m_MipBias": 0.0, "m_WrapU": 0, "m_WrapV": 0, "m_WrapW": 0},
            "m_LightmapFormat": 0, "m_ColorSpace": 1, "m_PlatformBlob": [], "image data": b"",
            "m_StreamData": {"offset": 0, "size": 0, "path": ""}})
        add(material, MATERIAL, {
            "m_Name": "Font Material", "m_Shader": pointer(TEXT_SHADER, 1), "m_ValidKeywords": [], "m_InvalidKeywords": [],
            "m_LightmapFlags": 4, "m_EnableInstancingVariants": False, "m_DoubleSidedGI": False, "m_CustomRenderQueue": -1,
            "stringTagMap": [], "disabledShaderPasses": [],
            "m_SavedProperties": {
                "m_TexEnvs": [("_MainTex", {"m_Texture": pointer(texture), "m_Scale": {"x": 1.0, "y": 1.0}, "m_Offset": {"x": 0.0, "y": 0.0}})],
                "m_Ints": [], "m_Floats": [], "m_Colors": [("_Color", {"r": 1.0, "g": 1.0, "b": 1.0, "a": 1.0})]},
            "m_BuildTextureStacks": []})
        add(font, FONT, {
            "m_Name": name, "m_LineSpacing": rise - fall + gap, "m_DefaultMaterial": pointer(material), "m_FontSize": SIZE,
            "m_Texture": pointer(texture), "m_AsciiStartOffset": 0, "m_Tracking": 1.0, "m_CharacterSpacing": 0,
            "m_CharacterPadding": 1, "m_ConvertCase": -2, "m_CharacterRects": [], "m_KerningValues": [], "m_PixelScale": 0.1,
            "m_FontData": list(path.read_bytes()), "m_Ascent": rise, "m_Descent": fall, "m_DefaultStyle": 0,
            "m_FontNames": [info["name"].getDebugName(1)], "m_FallbackFonts": [], "m_FontRenderingMode": 0,
            "m_UseLegacyBoundsCalculation": False, "m_ShouldRoundAdvanceValue": True})
        start = len(preload)
        preload += [pointer(TEXT_SHADER, 1), pointer(texture), pointer(material), pointer(font)]
        container.append((f"assets/{name.lower()}.ttf", {"preloadIndex": start, "preloadSize": 4, "asset": pointer(font)}))
    add(1, BUNDLE, {
        "m_Name": "theatercommand-fonts", "m_PreloadTable": preload, "m_Container": container,
        "m_MainAsset": {"preloadIndex": 0, "preloadSize": 0, "asset": pointer(0)}, "m_RuntimeCompatibility": 1,
        "m_AssetBundleName": "theatercommand-fonts", "m_Dependencies": [], "m_IsStreamedSceneAssetBundle": False,
        "m_ExplicitDataLayout": 0, "m_PathFlags": 7, "m_SceneHashes": []})
    bundle.files = {CAB: assets}
    (FONTS / "fonts.bundle").write_bytes(bundle.save(packer="lz4"))


if __name__ == "__main__":
    main()
