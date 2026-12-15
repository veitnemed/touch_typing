from test_live_practice_flow import PracticeFlow
from platform_linux import EngineError
import csv,sys

out=csv.writer(sys.stdout,lineterminator="\n")
out.writerow(["version","late_event","status","same_session","solved","paused","finished","profile_written"])
for command in ("selection-key","selection-pause","selection-resume","selection-finish","selection-leave","selection-demo","selection-result","selection-start"):
    case=PracticeFlow()
    case.setUp()
    try:
        prior=case.begin(seed=7)["session"]
        active=case.begin(seed=19)
        if command=="selection-resume":
            active=case.engine.call("selection-pause")
        elif command in ("selection-leave","selection-finish"):
            active=case.tap("F8")
        status="reply"
        try:
            case.engine.call(command, session=prior, key="F8",pressed=True,repeat=False,
                             id="quick-open",desktopProfile="ubuntu",practiceSeconds=600,verifyClock=True)
        except EngineError:
            status="rejected"
        try:
            state=case.engine.call("selection-state")
        except EngineError:
            state={}
        out.writerow([sys.argv[1],command,status,active['session']==state.get('session'),state.get('solved'),state.get('paused'),state.get('finished'),case.path.exists()])
    finally:case.doCleanups()
