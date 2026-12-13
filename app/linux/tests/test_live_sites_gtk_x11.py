"""Real GTK Live sites: visible document, find, pointer and link navigation.

Run against the 2.9.6 engine with an isolated Xvfb/profile. WEB_SMALL=1
selects 960×600; default 1672×941. Both runs exercise 100% and 125%.
"""
import ctypes as C
import os
import re
import subprocess
from pathlib import Path

import gi
gi.require_version("Graphene", "1.0")
from gi.repository import GdkX11, Graphene
from test_preview2_native import QA, ptr, x, xt
from test_selection_live_x11 import EditorWindow
from test_night_express import RU_KEYS


class SitesWindow(EditorWindow):
    def __init__(self):
        super().__init__()
        self.window_size = (960,600) if os.getenv("WEB_SMALL") else (1672,941)

    def do_activate(self): QA.do_activate(self)

    def call(self, operation, **payload):
        if operation == "selection-start": payload.update(seed=13, verifyClock=True)
        return super().call(operation, **payload)

    @staticmethod
    def active(view):
        return next((w for w in view.state["scene"]["windows"] if w.get("active")), {})

    def web_page(self, view):
        return self.active(view).get("fieldPage") or {}

    def snap(self, family, name, scale):
        for _ in range(5): yield
        size = "small" if os.getenv("WEB_SMALL") else "large"
        self.capture_widget_png(Path(os.environ["TOUCH_TYPING_QA_OUTPUT"]) / f"{family}-{name}-{size}-{scale}.png")

    def click_action(self, view, action, index=None, right=False):
        for _ in range(5): yield
        widget = view.canvas.desktop
        targets = [part for part in widget._notebook_hits
                   if part[1] == action and (index is None or part[3] == index)]
        assert targets, (action,index,[(p[1],p[3]) for p in widget._notebook_hits])
        bx,by,bw,bh = targets[-1][0]
        point = Graphene.Point().init(bx+bw-8 if right else bx+bw/2, by+bh/2)
        ok, point = widget.compute_point(self.window, point)
        assert ok
        sx,sy = self.window.get_surface_transform()
        rx,ry,child = C.c_int(),C.c_int(),C.c_ulong()
        assert x.XTranslateCoordinates(ptr,GdkX11.X11Surface.get_xid(self.window.get_surface()),
                    x.XDefaultRootWindow(ptr),round(point.x-sx),round(point.y-sy),
                    C.byref(rx),C.byref(ry),C.byref(child))
        xt.XTestFakeMotionEvent.argtypes=[C.c_void_p,C.c_int,C.c_int,C.c_int,C.c_ulong]
        xt.XTestFakeButtonEvent.argtypes=[C.c_void_p,C.c_uint,C.c_int,C.c_ulong]
        xt.XTestFakeMotionEvent(ptr,-1,rx.value,ry.value,0)
        xt.XTestFakeButtonEvent(ptr,1,1,0);xt.XTestFakeButtonEvent(ptr,1,0,0)
        x.XFlush(ptr)
        for _ in range(8): yield

    def start_site(self, group, number, domain):
        self.navigate("home"); self.open_reference_module(group); self.live_practice_seconds=0
        self.navigate("selection-live",selection_id=f"field-{group}-{number:02}")
        if os.getenv("WEB_LIGHT"): self.window.add_css_class("reference-light")
        for _ in range(20): yield
        self.focus_window(); view=self.selection
        if group=="chrome" and number in (1,3): yield from self.chord("LCtrl+2")
        if group=="chrome" and number==2: yield from self.chord("LCtrl+LShift+T")
        if group=="workday" and number==5:
            yield from self.chord("LAlt+LShift+Tab")
            if domain == "guide.test":
                yield from self.chord("LCtrl+LShift+T")
        if group=="workday" and number==8:
            for attempts in range(6):
                if domain in str(self.active(view).get("url")): break
                yield from self.physical("LAlt",True)
                for _ in range(attempts%3+1): yield from self.chord("Tab")
                yield from self.physical("LAlt",False)
        assert domain in str(self.active(view).get("url")), (domain,self.active(view).get("url"))
        return view

    def exercise(self):
        targets = (("chrome",1,"airtime.test","cinema"), ("chrome",2,"booking.test","travel"),
                   ("chrome",3,".test","ledger"), ("workday",5,"guide.test","guide"),
                   ("workday",5,"mail.test","journal"))
        for scale in (100,125):
            self.ui_scale.set_percent(scale)
            for group,number,domain,family in targets:
                view = yield from self.start_site(group,number,domain)
                page = self.web_page(view); web = page.get("web") or {}
                assert web.get("family") == family and web.get("items"), (family,web)
                if family in ("cinema","travel") and web.get("cover"):
                    for _ in range(5): yield
                    assert view.canvas.desktop._web_geometry["photo"], family
                yield from self.snap(family,"list",scale)
                # Keyboard requests are one-shot and do not replay on paint.
                geometry = view.canvas.desktop._web_geometry
                if geometry["maxScroll"] > 1:
                    initial = geometry["scroll"]
                    yield from self.chord("PageDown")
                    for _ in range(5): yield
                    moved = view.canvas.desktop._web_geometry["scroll"]
                    assert moved > initial, (family,geometry,view.canvas.desktop._web_geometry)
                    view.canvas.desktop.queue_draw()
                    for _ in range(6): yield
                    assert view.canvas.desktop._web_geometry["scroll"] == moved
                    yield from self.snap(family,"pagedown",scale)
                    yield from self.chord("PageUp")
                if family == "cinema":
                    # Compare the actual address-bar hit geometry across a
                    # browser-internal page and F7, not only the outer window.
                    def address_bounds():
                        matches=[p[0] for p in view.canvas.desktop._notebook_hits if p[1] == "browser-surface:address"]
                        assert matches
                        return tuple(round(v,2) for v in matches[-1])
                    for _ in range(5): yield
                    baseline=address_bounds()
                    source_url=self.active(view)["url"]
                    yield from self.chord("LCtrl+H")
                    for _ in range(5): yield
                    assert self.active(view)["url"] == "chrome://history"
                    assert address_bounds()==baseline, ("history",baseline,address_bounds())
                    yield from self.snap(family,"history",scale)
                    yield from self.chord("LCtrl+W")
                    for _ in range(5): yield
                    assert address_bounds()==baseline, ("closed history",baseline,address_bounds())
                    yield from self.chord("LCtrl+2")
                    for _ in range(5): yield
                    assert self.active(view)["url"] == source_url
                    assert address_bounds()==baseline, ("return",baseline,address_bounds())
                    live_session=view.state["session"]
                    yield from self.chord("F7")
                    assert view.demo_active
                    yield from self.chord("F7")
                    for _ in range(5): yield
                    assert view.state["session"]==live_session and address_bounds()==baseline
                if family == "cinema":
                    # A found page heading is selectable text, never an
                    # implicit activation of the previously selected row.
                    heading = str(web.get("title") or "")
                    word = re.search(r"[А-Яа-яЁё]{3,}",heading)
                    assert word, web
                    query = word.group(0)[:3].lower()
                    yield from self.chord("LCtrl+F")
                    yield from self.os_layout("RU")
                    for char in query: yield from self.chord(RU_KEYS[char])
                    yield from self.os_layout("EN")
                    for _ in range(100):
                        match=(self.web_page(view).get("web") or {}).get("match") or {}
                        if match.get("node")=="title": break
                        yield from self.chord("F3")
                    else: raise AssertionError(("page title",query,match))
                    start=int(match["start"])*2; end=start+int(match["length"])*2
                    fragment=heading.encode("utf-16-le")[start:end].decode("utf-16-le")
                    before=self.active(view)["url"]
                    yield from self.chord("Esc")
                    assert self.web_page(view)["web"].get("selection")
                    yield from self.snap(family,"title-selection",scale)
                    yield from self.chord("LCtrl+C")
                    assert view.state["clipboard"] == fragment, (fragment,view.state["clipboard"])
                    yield from self.chord("Enter")
                    assert self.active(view)["url"] == before and not self.web_page(view).get("detail")
                if family == "ledger":
                    # Column labels are part of the engine's searchable document.
                    columns = page.get("columns") or []
                    assert len(columns) >= 3, columns
                    word = re.search(r"[А-Яа-яЁё]{3,}",str(columns[2]))
                    assert word, columns
                    query = word.group(0)[:3].lower()
                    yield from self.chord("LCtrl+F")
                    yield from self.os_layout("RU")
                    for char in query: yield from self.chord(RU_KEYS[char])
                    yield from self.os_layout("EN")
                    for _ in range(100):
                        match=(self.web_page(view).get("web") or {}).get("match") or {}
                        if match.get("node")=="c2": break
                        yield from self.chord("F3")
                    else: raise AssertionError(("ledger header",query,match))
                    for _ in range(5): yield
                    geo=view.canvas.desktop._web_geometry
                    y,h=geo["targets"]["c2"]; top,bottom=geo["viewport"]
                    assert top <= y and y+h <= bottom+1, geo
                    yield from self.snap(family,"find-header",scale)
                    yield from self.click_action(view,"browser-surface:find-close")
                item = next(item for item in reversed(web["items"]) if item.get("code"))
                code,index = str(item["code"]),item["index"]
                yield from self.chord("LCtrl+F")
                if family in ("ledger", "cinema"): yield from self.chord("LCtrl+A")
                for char in code:
                    assert char.isascii() and char.isalnum(), code
                    yield from self.chord(char.upper())
                sought=f"i{index}.code"
                for _ in range(100):
                    match=(self.web_page(view).get("web") or {}).get("match") or {}
                    if match.get("node")==sought: break
                    yield from self.chord("F3")
                else: raise AssertionError((family,sought,self.web_page(view).get("web")))
                for _ in range(5): yield
                geometry=view.canvas.desktop._web_geometry
                y,h=geometry["targets"][sought]; top,bottom=geometry["viewport"]
                assert top <= y and y+min(h,bottom-top) <= bottom+1, (family,geometry)
                found=self.web_page(view)["web"]
                assert found["count"] >= 1 and 1 <= found["current"] <= found["count"]
                yield from self.snap(family,"find",scale)
                for action in ("find-next","find-prev"):
                    yield from self.click_action(view,"browser-surface:"+action)
                if family == "cinema":
                    # Cyrillic text is physically typed using the Russian
                    # layout; the result points to a visible exact fragment.
                    word = re.search(r"[А-Яа-яЁё]{3,}",str(item.get("name") or ""))
                    assert word, item
                    query = word.group(0)[:3].lower()
                    yield from self.chord("LCtrl+A")
                    yield from self.os_layout("RU")
                    for char in query: yield from self.chord(RU_KEYS[char])
                    yield from self.os_layout("EN")
                    assert self.active(view).get("input") == query
                    name_node=f"i{index}.name"
                    for _ in range(100):
                        match=(self.web_page(view).get("web") or {}).get("match") or {}
                        if match.get("node")==name_node: break
                        yield from self.chord("F3")
                    else: raise AssertionError((name_node,query))
                    for _ in range(5): yield
                    geo=view.canvas.desktop._web_geometry
                    y,h=geo["targets"][name_node];top,bottom=geo["viewport"]
                    assert top <= y and y+min(h,bottom-top) <= bottom+1, geo
                    yield from self.snap(family,"find-cyrillic",scale)
                    # Esc closes find but keeps the actual matching fragment
                    # as a blue browser selection, not the entire row.
                    selected_match = dict(match)
                    raw = str(item["name"]).encode("utf-16-le")
                    start = int(match["start"])*2
                    end = start + int(match["length"])*2
                    fragment = raw[start:end].decode("utf-16-le")
                    yield from self.chord("Esc")
                    web_after = self.web_page(view)["web"]
                    assert self.active(view).get("focus") != "find"
                    assert web_after.get("selection") and web_after.get("match") == selected_match
                    assert not web_after.get("current") and not web_after.get("count")
                    yield from self.snap(family,"selected-fragment",scale)
                    previous_url = self.active(view)["url"]
                    yield from self.chord("LCtrl+C")
                    assert view.state["clipboard"] == fragment, (fragment,view.state["clipboard"])
                    yield from self.chord("Enter")
                    assert self.active(view)["url"] != previous_url and self.web_page(view).get("detail"), (previous_url,self.active(view)["url"],self.web_page(view))
                else:
                    yield from self.click_action(view,"browser-surface:find-close")
                    assert self.active(view).get("focus") != "find"
                if family != "cinema":
                    yield from self.click_action(view,"field-page:select",index,right=True)
                    assert self.web_page(view)["cursor"] == index
                    yield from self.click_action(view,"field-page:open",index)
                    assert self.web_page(view).get("detail")
                detail=self.web_page(view)["web"]
                assert detail["items"][0]["index"] == index
                yield from self.snap(family,"detail",scale)
                if detail.get("links"):
                    yield from self.chord("Tab")
                    detail=self.web_page(view)["web"]
                    link=detail["link"]
                    assert link >= 0, detail
                    yield from self.snap(family,"link-focus",scale)
                    before=self.active(view)["url"]
                    if family == "cinema":
                        assert link == 0 and len(detail["links"]) >= 2, detail
                        assert detail["links"][1].get("copy") and not detail["links"][1].get("url")
                        yield from self.chord("Tab")
                        assert self.web_page(view)["web"]["link"] == 1
                        yield from self.snap(family,"copy-focus",scale)
                        yield from self.chord("Enter")
                        assert self.active(view)["url"] == before
                        focused = self.window.get_focus()
                        assert focused and focused.get_mapped() and not view.state.get("paused") and not view.demo_active
                        complete = " · ".join(str(item.get(key) or "") for key in ("code","name","value"))
                        assert view.state["clipboard"] == complete, (complete,view.state["clipboard"])
                        assert view.state["clipboard"] != fragment
                        yield from self.chord("LShift+Tab")
                        assert self.web_page(view)["web"]["link"] == 0
                    yield from self.click_action(view,"field-page:link",link)
                    assert self.active(view)["url"] != before
                    yield from self.chord("LAlt+Left")
                    assert self.active(view)["url"] == before
                print("PASS",family,scale,"real find, focus, selection and navigation",flush=True)
        print("PASS all five real web families",flush=True)


if __name__ == "__main__":
    subprocess.run(["setxkbmap","-layout","us,ru","-option",""],check=True)
    app=SitesWindow();status=app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
