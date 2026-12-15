"""Identify the native owner of leftover widgets in a synthetic GTK session."""
import gc
import subprocess
from collections import Counter
from types import FunctionType, MethodType, CellType
from test_route_lifetime_x11 import RouteLifetime


def holders(obj):
    names = []
    for ref in gc.get_referrers(obj):
        if isinstance(ref, MethodType):
            names.append(ref.__qualname__)
        elif isinstance(ref, dict):
            names.append("attr:" + ",".join(key for key, value in ref.items()
                                              if isinstance(key, str) and key.isidentifier() and value is obj))
        elif isinstance(ref, CellType):
            for closure in gc.get_referrers(ref):
                if isinstance(closure, tuple):
                    for fn in gc.get_referrers(closure):
                        if isinstance(fn, FunctionType):
                            names.append("callback:" + fn.__qualname__)
        else:
            names.append(type(ref).__name__)
    return Counter(names).most_common(6)


def inspect(control):
    path = []
    while control is not None:
        path.append((type(control).__name__, control.__grefcount__, list(control.get_css_classes())[:2], holders(control)))
        control = control.get_parent()
    print("Owner path", path, flush=True)


class Inspect(RouteLifetime):
    def watch(self, tag, control):
        super().watch(tag, control)
        if tag == "editor":
            for name in ("workspace", "workspace_overlay", "info_overlay", "editor_content", "artifact_art"):
                self.watched[name].append(getattr(control, name).weak_ref())
        if tag == "typing":
            for name in ("typing_hero", "typing_text", "typing_paint_toggle", "typing_controls"):
                self.watched[name].append(getattr(self, name).weak_ref())

    def examine_other_views(self):
        results = yield from super().examine_other_views()
        interests = {"SelectionNotebook", "PracticeLine", "ArcadeFeedback", "EditorStatus",
                     "ActivityMark", "CodePracticeView", "ArtifactArt", "ReferenceGlyph", "WorkshopChart"}
        for obj in gc.get_objects():
            kind = type(obj).__name__
            if kind in interests:
                interests.remove(kind)
                inspect(obj)
        return results


if __name__ == "__main__":
    subprocess.run(["setxkbmap", "-layout", "us,ru", "-option", ""], check=True)
    app = Inspect()
    status = app.run([])
    raise SystemExit(1 if app.smoke_failure else status)
