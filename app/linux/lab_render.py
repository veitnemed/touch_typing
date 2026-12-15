"""Palette and raster primitives shared by the Live surfaces."""

from functools import lru_cache
from math import ceil, sqrt

from gi.repository import Gdk, GLib

# GitHub Dark Default role mapping: primer/github-vscode-theme, src/theme.js.
CODE_BG = "#0d1117"
CODE_INSET = "#010409"
CODE_FG = "#e6edf3"
CODE_MUTED = "#7d8590"
CODE_LINE_NO = "#87919d"
CODE_STATUS = "#a4aeb9"
CODE_LIST_SELECTION = "#2d3239"
CODE_BORDER = "#30363d"
CODE_ROW = "#171b22"
CODE_FOCUS = "#2f81f7"
CODE_SELECTION = "#264f78"
CODE_SYNTAX = {"keyword": "#ff7b72", "operator": "#ff7b72", "string": "#a5d6ff",
               "comment": "#8b949e", "number": "#79c0ff", "function": "#d2a8ff", "variable": "#ffa657"}
LIGHT_CODE_SYNTAX = {"keyword": "#a3243d", "operator": "#a3243d", "string": "#165481",
                     "comment": "#586875", "number": "#245baa", "function": "#643981", "variable": "#8e4116"}

# The editor and the notebook rail share the same vector outlines.
WORKBENCH_PATHS = {
    "copy": (((2, 11), (2, 2), (10, 2), (10, 4)), ((2, 11), (4, 11)),
             ((5, 5), (14, 5), (14, 14), (5, 14), (5, 5))),
    "files": (((2.5, 11), (2.5, 2), (9.5, 2), (11.5, 4), (11.5, 5)),
              ((5, 5), (11.5, 5), (13.5, 7), (13.5, 14), (5, 14), (5, 5))),
    "search": (((10.5, 10.5), (14, 14)),),
    "branch": (((4, 5.5), (4, 10.5)), ((11.5, 6), (11.5, 7.5), (9.5, 9.5), (4, 9.5))),
    "terminal": (((1.5, 2.5), (14.5, 2.5), (14.5, 13.5), (1.5, 13.5), (1.5, 2.5)),
                 ((4, 5), (6.5, 7), (4, 9)), ((8, 10), (12, 10))),
    "extensions": (((1.8, 2), (7, 2), (7, 7), (1.8, 7), (1.8, 2)),
                   ((9, 2), (14.2, 2), (14.2, 7), (9, 7), (9, 2)),
                   ((1.8, 9), (7, 9), (7, 14), (1.8, 14), (1.8, 9)),
                   ((9, 9), (14.2, 9), (14.2, 14), (9, 14), (9, 9))),
    "editors": (((2, 2.5), (14, 2.5), (14, 6), (2, 6), (2, 2.5)),
                ((2, 9.5), (14, 9.5), (14, 13), (2, 13), (2, 9.5))),
    "run": (((4, 2), (14, 8), (4, 14), (4, 2)),),
    "error": (((5.6, 5.6), (10.4, 10.4)), ((5.6, 10.4), (10.4, 5.6))),
    "warning": (((8, 1.7), (15, 14), (1, 14), (8, 1.7)), ((8, 6), (8, 9)), ((8, 11.2), (8, 11.4))),
}
# Centre, outer radius and inner radius in the same 16-unit grid.
WORKBENCH_RINGS = {
    "branch": tuple((x, y, 2.65, 1.3) for x, y in ((4, 3.5), (4, 12.5), (11.5, 4))),
    "search": ((6.3, 6.3, 4.7, 3.2),),
    "error": ((8, 8, 7.4, 6.05),),
}

# Light variants follow the original semantic roles. Keep icon colors and
# already-light web pages intact; split surface tones from text and glyph ink.
LIGHT_SURFACES = {
    # Ubuntu shell and its instructional overlays.
    "#53525a": "#e8d9e8", "#33343d": "#d6dce8", "#202027": "#becbdc",
    "#261f2b": "#f4edf5", "#241e2c": "#e6dce9", "#24232e": "#f6f2f8",
    "#292833": "#f5f1f8", "#292932": "#fbf8fd", "#464851": "#dfd2e9",
    "#818498": "#cfbbdf", "#7c5b75": "#b4a3c1", "#e1d1e0": "#674881",
    "#28282e": "#edf1f8", "#32333d": "#edf1f8", "#16151b": "rgba(53,67,85,.19)",
    "#303036": "#d5dde8", "#66616c": "#b8becb", "#242427": "#eef2f7",
    # Windows shell and its instructional overlays.
    "#06264c": "#d9eafa", "#064b87": "#b9dcf8", "#087cba": "#96cdef",
    "#063e82": "#c1d8f0", "#43dcfb": "#ecfcff", "#1cb3e7": "#c8f7fe",
    "#1093c8": "#b3e8fa", "#167dbc": "#a6dbf3",
    "rgba(1,9,37,.40)": "rgba(87,142,194,.12)", "rgba(0,5,28,.38)": "rgba(40,89,137,.12)",
    "#101a29": "#e9f2f9", "#192b3f": "#ecf4fb", "#263f57": "#cce2f5",
    "#30425a": "#d1e3f6", "#19212b": "#e8f0f7", "#202832": "#f3f8fc",
    "#34485b": "#d6e7f7", "#10243b": "#e0eef9", "#152a42": "#f7fbff",
    "#20354b": "#e3edf7", "#24517b": "#ddebf8", "#286090": "#c7e2f6",
    "#1762a1": "#cfebfc", "#1d4c77": "#dae7f7", "#176197": "#d3eaf7", "#28405b": "#e0eaf4",
    "#4f6883": "#9cb5c9", "rgba(7,20,38,.91)": "rgba(217,233,246,.95)",
    "#e9f1ff": "#516f8b", "#d3e0ed": "#486782",
    # Chrome tabs, toolbar, browser popovers and history.
    "#202124": "#edf1f7", "#202020": "#cbd5e3", "#20211f": "#dee9f9",
    "#222326": "#d8e4f6", "#272727": "#dce5f2", "#282828": "#dce5f2",
    "#292b28": "#ffffff", "#32332f": "#f1f5fb", "#3d3d3d": "#f7faff",
    "#415c84": "#c8ddff", "#646464": "#cddcf0", "#686868": "#ccd9ed",
    "#16171a": "#adbacb", "#27282b": "#f9fbff", "#303134": "#edf3fb",
    "#41536d": "#d4e4fa", "#212225": "#c3cfdf", "#252629": "#f3f6fb",
    "#292929": "#ffffff", "#2d2e31": "#ffffff", "#384962": "#d7e7fa",
    "#3b3c40": "#e3ebf5", "#3c3d41": "#c8d4e3", "#515357": "#c1cddd",
    # VS Code editor, notebook, diffs, lists and terminal tabs.
    CODE_BG: "#fafcff", CODE_INSET: "#eff3f8", CODE_BORDER: "#d3deeb",
    CODE_ROW: "#f3f6fc", CODE_LIST_SELECTION: "#d9e8f8", CODE_SELECTION: "#c9e0ff",
    CODE_FG: "#254c76", CODE_FOCUS: "#246db4",
    "#1f1f1f": "#f3f6fa", "#161b22": "#f5f8fc", "#121419": "#e5ecf5",
    "#27323c": "#e8f1fa", "#455462": "#abc1d7", "#182821": "#e5f4ec",
    "#1f2937": "#eef3f9", "#142b22": "#e6f5eb", "#351b21": "#fae8ed",
    "#11161d": "#f4f7fb", "#25191d": "#faeef1", "#535b65": "#acbdcf",
    "#131519": "#c8d4e1", "#191e24": "#ffffff", "#252a31": "#f0f5fa",
    "#374d67": "#d7e8fa", "#404750": "#acbed2", "#556d89": "#8aa8c8",
    "#191b1f": "#ecf2f8", "#202328": "#f1f5fa", "#25282e": "#d3deea",
    "#344558": "#d3e5f7", "#353b43": "#c4d2e1", "#35629b": "#c7dffb",
    "#385677": "#c6dbf5",
    # Bash and PowerShell retain different surface tints in either theme.
    "#181818": "#fbfcfe", "#012456": "#edf5ff", "#291726": "#faf2f8",
    "#566272": "#c7d3df", "#a9bacb": "#60758a", "#303c47": "#dcebf7",
}

LIGHT_FOREGROUND = {
    CODE_FG: "#202e3d", CODE_MUTED: "#4d6276", CODE_LINE_NO: "#546a80", CODE_STATUS: "#455a70", CODE_FOCUS: "#235f9f",
    "#eeeeef": "#26394b", "#c0bfca": "#47566c", "#eeeef1": "#26374b",
    "#e2eaf3": "#29445e", "#f2f5fa": "#2a4a68", "#74caff": "#286b9e",
    "#d2deea": "#3e5870", "#bfccd7": "#3d5771", "#f3f6f9": "#263c55",
    "#e9f0f8": "#2c4560", "#d1e1f3": "#405b75", "#e1ecf9": "#29455e",
    "#b7babc": "#4e6073", "#b8babc": "#4e6073", "#bcbcbc": "#475a70",
    "#bcbcbe": "#475a70", "#c4c7c5": "#3e536b", "#dededc": "#334b62",
    "#e1e1e1": "#30465d", "#e2e2e2": "#293e55", "#e4e4e4": "#293e55",
    "#e7e7e7": "#293f57", "#eeeeee": "#293e55", "#f2f2f2": "#273e56",
    "#f3f3f3": "#243d56", "#f5f5f5": "#25425e", "#757773": "#65768a",
    "#bdc1c6": "#495d72", "#c2c8d0": "#4b6075", "#d4e3fb": "#285d94",
    "#f3f4f6": "#273e55", "#a7c6fa": "#285b95",
    "#9da7b3": "#4e6276", "#a5acb5": "#4a5d72", "#e6e9ee": "#273c52",
    "#bfc7d1": "#415971", "#9ba6b2": "#52677e", "#b1bdcb": "#455c74",
    "#b4c1ce": "#445c74", "#bbc3cd": "#475e74", "#edf0f5": "#24394c",
    "#eef2f6": "#273d52", "#b4bfcd": "#465d74", "#c6ccd4": "#3d576f",
    "#d1dceb": "#344e66", "#e1e9ef": "#2d465b", "#eef1f8": "#2a4159",
    "#a5d6ff": "#244f7e", "#93d4b0": "#286348", "#accfae": "#295b3f",
    "#9dc9a8": "#2c6447", "#f3cc73": "#77520c", "#d3ae78": "#78521c",
    "#58a6ff": "#246bb2", "#b1bac4": "#516375", "#8b949e": "#526474",
    "#7ee787": "#25643d", "#ff7b72": "#a22c43", "#f78166": "#a74530",
    "#ff9b92": "#972e43", "#d29922": "#81560e",
    "#e7effb": "#183d66", "#dccfdc": "#4c3b55", "#f1c77c": "#794c10", "#e5efe4": "#2d5342",
    "#a9bacb": "#4a6076", "#c8d3de": "#425b71",
}


@lru_cache(maxsize=256)
def ink(value):
    result = Gdk.RGBA()
    result.parse(value)
    return result


@lru_cache(maxsize=1)
def chrome_badge():
    """Create the same three tangent color fields as the WPF vector.

    A small anti-aliased texture works on the minimum GTK version without
    a host browser icon, SVG loader or optional PyGObject Cairo converter.
    """
    size = 72
    root3 = sqrt(3)
    red, yellow, green = (234,67,53), (251,188,5), (52,168,83)
    blue, ring = (26,115,232), (232,240,254)
    rgba = bytearray()
    for row in range(size):
        for col in range(size):
            count, r, g, b = 0, 0, 0, 0
            for ox, oy in ((.25,.25),(.75,.25),(.25,.75),(.75,.75)):
                x, y = (col+ox)/size, (row+oy)/size
                radius = (x-.5)**2+(y-.5)**2
                if radius > .25:
                    continue
                if radius < .213**2:
                    color = blue
                elif radius < .26**2:
                    color = ring
                elif (y <= .25 if x >= .5 else y <= .25+root3*(x-(.5-root3/4))):
                    color = red
                elif x >= .5 and (y <= .625 or x > .5+(1-y)/root3):
                    color = yellow
                else:
                    color = green
                count += 1
                r += color[0]; g += color[1]; b += color[2]
            rgba.extend((r//count,g//count,b//count,round(255*count/4)) if count else (0,0,0,0))
    return Gdk.MemoryTexture.new(size,size,Gdk.MemoryFormat.R8G8B8A8,GLib.Bytes.new(bytes(rgba)),size*4)


@lru_cache(maxsize=4)
def win_shell_glyph(kind):
    """Original 24-unit silhouettes, rasterised once (GTK 4.8 does not have GskPath).
    Alpha coverage is generated from the edges; no symbol font or host icon dependency.
    The WPF paths in WindowsShellGlyph use the same coordinates."""
    marks = {
        "code": (("#2489ca", ((1,7),(4,5),(18,15),(18,23))),
                 ("#1679b8", ((1,17),(17,2),(20,1),(22,2),(18,10),(4,19))),
                 ("#36aaf2", ((17,2),(20,1),(23,3),(23,21),(19,23),(17,22)))),
        "files": (("#df9b30", ((1,5),(9,5),(12,8),(22,8),(22,20),(1,20))),
                  ("#fff0b1", ((3,8),(21,8),(21,18),(3,18))),
                  ("#f9cb58", ((1,10),(23,10),(22,21),(2,21))),
                  ("#2784c3", ((6,16),(18,16),(18,19),(6,19)))),
        "download": (("#279586", ((9,2),(15,2),(15,12),(21,12),(12,22),(3,12),(9,12))),),
        "desktop": (("#287cb6", ((1,3),(23,3),(23,17),(13,17),(13,19),(19,19),(19,21),(5,21),(5,19),(11,19),(11,17),(1,17))),
                    ("#86c7f2", ((3,5),(21,5),(21,14),(3,14)))),
    }
    size = 60
    colors = [tuple(bytes.fromhex(color[1:])) for color,_ in marks[kind]]
    # Sample at 2x the final texture size, scan-converting every polygon once per row.
    pixels = bytearray()
    for row in range(size):
        rows = []
        for oy in (.25,.75):
            y = (row+oy)*24/size
            line = [-1]*(size*2)
            for layer,(_,poly) in enumerate(marks[kind]):
                hits = sorted(x0+(y-y0)*(x1-x0)/(y1-y0) for (x0,y0),(x1,y1)
                              in zip(poly,poly[1:]+poly[:1]) if (y0>y)!=(y1>y))
                for a,b in zip(hits[::2],hits[1::2]):
                    lo=max(0,ceil(a*size/12-.5)); hi=min(size*2,ceil(b*size/12-.5))
                    line[lo:hi]=[layer]*(hi-lo)
            rows.append(line)
        for i in range(0,size*2,2):
            covered = [colors[j] for j in (rows[0][i],rows[0][i+1],rows[1][i],rows[1][i+1]) if j>=0]
            pixels.extend(tuple(round(sum(c)/len(covered)) for c in zip(*covered))+(round(255*len(covered)/4),)
                          if covered else (0,0,0,0))
    return Gdk.MemoryTexture.new(size,size,Gdk.MemoryFormat.R8G8B8A8,GLib.Bytes.new(bytes(pixels)),size*4)
