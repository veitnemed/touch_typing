"""Ordered engine replies for Live and hotkey input on the GTK thread."""

from collections import deque

from platform_linux import EngineError


class PracticeInput:
    def __init__(self, engine, dispatch, failure, warning):
        self.engine = engine
        self.dispatch = dispatch
        self.failure = failure
        self.warning = warning
        self.pending = deque()
        self.generation = 0

    def reset(self):
        # Requests already accepted by the engine remain in its command queue.
        # A newer transition supplies its own authoritative snapshot.
        self.generation += 1
        self.pending.clear()

    @property
    def input_pending(self):
        return any(not poll for _, _, poll in self.pending)

    def request(self, operation, receive, *, poll=False, **payload):
        if poll and self.pending:
            return
        generation, engine = self.generation, self.engine()
        try:
            future = engine.submit(operation, **payload)
        except EngineError as error:
            self.failure(error, engine.disconnected)
            return
        self.pending.append((future, receive, poll))
        future.add_done_callback(lambda _: self.dispatch(self.deliver, engine, generation))

    def deliver(self, engine, generation):
        while (generation == self.generation and engine is self.engine()
               and self.pending and self.pending[0][0].done()):
            future, receive, _ = self.pending.popleft()
            try:
                reply = future.result()
                if engine.disconnected:
                    raise EngineError(engine.connection_lost)
            except EngineError as error:
                self.failure(error, engine.disconnected)
                continue
            receive(reply)
            if future.storage_error and engine is self.engine():
                self.warning(future.storage_error)
        return False
