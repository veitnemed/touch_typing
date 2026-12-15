"""Ordering and lifetime of GTK typing requests, independent of the widgets."""

from dataclasses import dataclass

from platform_linux import EngineError


@dataclass(frozen=True)
class TypedKey:
    physical: str
    text: str
    layout: str
    bare_space: bool = True


class TypingSession:
    def __init__(self, engine, dispatch, failure, warning):
        self.engine = engine
        self.dispatch = dispatch
        self.failure = failure
        self.warning = warning
        self.generation = 0
        self.reset()

    def reset(self):
        self.generation += 1
        self.attempt = None
        self.phase = None
        self.pending = 0
        self.poll_tail = None

    def attach(self, state):
        self.reset()
        self.attempt = state["id"]

    def request(self, operation, receive, *, snapshot=True, timeout=None, **payload):
        engine = self.engine()
        generation, attempt = self.generation, self.attempt
        layout = payload.get("layout")
        polling = operation == "typing-state"
        if polling and self.poll_tail and self.poll_tail[0] == layout:
            return
        self.poll_tail = None
        try:
            future = engine.submit(operation, timeout=timeout, **payload)
        except EngineError as error:
            self.failure(error, engine.disconnected)
            return
        if polling:
            self.poll_tail = (layout, future)
        else:
            self.pending += 1

        def deliver(completed):
            if self.generation != generation or self.attempt != attempt or self.engine() is not engine:
                return False
            if polling:
                if self.poll_tail and self.poll_tail[1] is future:
                    self.poll_tail = None
            else:
                self.pending -= 1
            try:
                value = completed.result()
                if engine.disconnected:
                    raise EngineError(engine.connection_lost)
            except EngineError as error:
                self.failure(error, engine.disconnected)
            else:
                if attempt and snapshot and (not isinstance(value, dict) or value.get("id") != attempt):
                    self.failure(EngineError("Ответ не относится к текущему занятию. Начните новое из каталога."), True)
                else:
                    receive(value)
                    if completed.storage_error and self.engine() is engine:
                        self.warning(completed.storage_error)
            return False

        future.add_done_callback(lambda completed: self.dispatch(deliver, completed))
        return future

    def start(self, operation, receive, **payload):
        self.reset()
        self.phase = "starting"
        self.request(operation, lambda state: self.transition_finished(receive, state), snapshot=False, **payload)

    def resume(self, operation, receive, **payload):
        if self.phase:
            return
        self.phase = "resuming"
        self.request(operation, lambda state: self.transition_finished(receive, state), **payload)

    def transition_finished(self, receive, state):
        self.phase = None
        receive(state)

    def finish(self, operation, layout, wants_result, receive, **options):
        # Pending input still reaches the engine before the exit operation;
        # only its old view callbacks are discarded.
        self.reset()
        self.phase = "closing"

        def stopped(_):
            if wants_result():
                self.request("typing-result", receive, snapshot=False, layout=layout)
            else:
                receive(None)

        self.request(operation, stopped, snapshot=False, layout=layout, **options)

    def input(self, event, receive, edit=None):
        if edit is None:
            self.request("typing-key", receive, text=event.text, layout=event.layout, physicalKey=event.physical)
        else:
            self.request("typing-code-edit", receive, key=edit, layout=event.layout)
