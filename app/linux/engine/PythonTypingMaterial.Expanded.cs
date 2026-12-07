using System;
using System.Linq;

namespace TouchTypingStudio;

internal static partial class PythonTypingMaterial
{
    private static Func<Random, string>[][] Extend(Func<Random, string>[][] original, string[][] additional) =>
        original.Zip(additional, (bank, exercises) => bank.Concat(Fixed(exercises)).ToArray()).ToArray();

    private static string[][] AdditionalPython() =>
    [
        [
            """
            def stream(source):
                while source:
                    yield next(source)
                    break

            for value in stream(iter(range(int(True)))):
                print(value)
            """,
            """
            def verify(value):
                match value:
                    case True:
                        return str(value)
                    case None:
                        return str()

            print(verify(bool(int(True))))
            """,
            """
            def safeconvert(value):
                try:
                    return float(value)
                except TypeError:
                    return None
                finally:
                    print(type(value))

            print(safeconvert(None))
            """,
            """
            def adapter(transform):
                def apply(value):
                    return transform(value)
                return apply

            print(adapter(str)(True))
            """,
            """
            from contextlib import nullcontext

            with nullcontext(bool()) as result:
                assert not result
                print(result)
            """,
            """
            from asyncio import run
            from asyncio import sleep

            async def signal():
                await sleep(int(False))
                return bool(int(True))

            print(run(signal()))
            """,
            """
            class Missing(Exception):
                pass

            def require(container):
                if not container:
                    raise Missing()
                return min(container)

            try:
                require(set())
            except Missing:
                print(None)
            """,
            """
            def flatten(batches):
                for batch in batches:
                    yield from batch

            print(tuple(flatten(zip(range(int(True))))))
            """
        ],
        [
            """
            from collections import deque

            queue = deque(["root"])
            graph = {"root": ["left", "right"], "left": [], "right": []}
            visited = set()
            while queue:
                current = queue.popleft()
                if current not in visited:
                    queue.extend(graph[current])
                    visited.add(current)

            print(sorted(visited))
            """,
            """
            def dispatch(event):
                match event:
                    case {"type": "ping", "ports": [first, *others]}:
                        return first, len(others)
                    case _:
                        return None

            print(dispatch({"type": "ping", "ports": [80, 443]}))
            """,
            """
            from io import StringIO
            import csv

            with StringIO("label,amount\nink,12\npaper,8\n") as buffer:
                totals = {row["label"]: int(row["amount"]) for row in csv.DictReader(buffer)}

            print(totals["paper"])
            """,
            """
            from heapq import heappush, heappop

            priorities = {"logs": 9, "index": 2, "cache": 4}
            pending = []
            for name, priority in priorities.items():
                heappush(pending, (priority, name))

            while pending:
                print(heappop(pending)[1])
            """,
            """
            class Cursor:
                def __init__(self, path):
                    self.path = list(path)

                def __iter__(self):
                    yield from self.path[::-1]

            route = {"stations": ["East", "Central", "West"]}
            print(list(Cursor(route["stations"])))
            """,
            """
            from decimal import Decimal
            from functools import reduce

            prices = [Decimal("3.45"), Decimal("2.12"), Decimal("6.55")]
            subtotal = reduce(lambda left, right: left + right, prices)
            print({"total": subtotal.quantize(Decimal("0.1"))})
            """,
            """
            from concurrent.futures import ThreadPoolExecutor

            records = {"red": [1, 2, 3], "blue": [7, 9]}
            with ThreadPoolExecutor(max_workers=2) as pool:
                totals = dict(zip(records, pool.map(sum, records.values())))

            print(totals["red"])
            """,
            """
            from string import Template

            receipt = Template("item: $name")
            records = [{"name": "notebook"}, {"name": "folder"}]
            for record in records:
                message = receipt.substitute(**record)
                print(message)
            """
        ],
        [
            """
            from contextlib import asynccontextmanager
            import asyncio

            @asynccontextmanager
            async def opened(channels: list[str]):
                try:
                    yield {name: index for index, name in enumerate(channels)}
                finally:
                    channels.clear()

            async def run():
                async with opened(["worker", "clock"]) as handles:
                    print(f"clock={handles['clock']}")

            asyncio.run(run())
            """,
            """
            from enum import Enum, unique

            @unique
            class Direction(Enum):
                NEXT = 1
                BACK = -1

            def navigate(items: list[str], position: int, step: Direction):
                return items[(position + step.value) % len(items)]

            assert navigate(["home", "help"], 0, Direction.BACK) == "help"
            """,
            """
            from abc import ABC, abstractmethod
            from itertools import pairwise

            class Reader(ABC):
                @abstractmethod
                def collect(self) -> list[int]:
                    raise NotImplementedError

            class Counter(Reader):
                def collect(self):
                    return [3, 5, 6, 11]

            print([b - a for a, b in pairwise(Counter().collect())])
            """,
            """
            from functools import singledispatch
            from ipaddress import IPv4Address

            @singledispatch
            def serialize(value):
                raise TypeError(f"unsupported: {type(value)!r}")

            @serialize.register
            def _(value: IPv4Address):
                return value.packed.hex(":")

            print(serialize(IPv4Address("192.0.2.1")))
            """,
            """
            from contextlib import contextmanager
            from io import BytesIO

            @contextmanager
            def frame(payload: bytes):
                with BytesIO() as buffer:
                    buffer.write(len(payload).to_bytes(2, "big"))
                    buffer.write(payload)
                    yield buffer.getvalue()

            with frame(b"OK") as data:
                assert data[:2] == b"\x00\x02"
                print(data[2:].decode("ascii"))
            """,
            """
            from dataclasses import dataclass, field

            @dataclass(order=True, slots=True)
            class Event:
                priority: int
                name: str = field(compare=False)

            events = sorted([Event(10, "report"), Event(2, "upload")])
            print(f"{events[0].name=}")
            """,
            """
            from unittest.mock import patch

            @patch("builtins.input", return_value="  yes  ")
            def check_answer(read):
                assert input("continue? ").strip().lower() == "yes"
                read.assert_called_once_with("continue? ")

            check_answer()
            """,
            """
            from statistics import median
            from functools import wraps

            def rounded(places):
                def decorate(method):
                    @wraps(method)
                    def wrapped(*args, **kwargs):
                        return round(method(*args, **kwargs), places)
                    return wrapped
                return decorate

            @rounded(1)
            def central(values: list[float]):
                return median(values)

            print(central([1.252, 5.57]))
            """
        ]
    ];

    private static string[][] AdditionalMixed() =>
    [
        [
            """
            # пустой источник сразу завершает обход
            def read(source):
                for value in source:
                    yield value

            print(list(read(iter(tuple()))))
            """,
            """
            # проверяем исключение там где оно возникает
            def safe(value):
                try:
                    return int(value)
                except TypeError:
                    return None

            print(safe(None))
            """,
            """
            # создаём обработчик для каждого типа данных
            def prepare(convert):
                def handle(value):
                    return convert(value)
                return handle

            print(prepare(str)(False))
            """,
            """
            # задача отдаёт управление соседней корутине
            from asyncio import run
            from asyncio import sleep

            async def ready():
                await sleep(int(False))
                return True

            print(run(ready()))
            """,
            """
            # разбираем ответ без обращения к сети
            def explain(answer):
                match answer:
                    case True:
                        return str(answer)
                    case None:
                        return str()

            print(explain(bool()))
            """
        ],
        [
            """
            # для каждого города выбираем ближайший причал
            cities = {"Пермь": [12, 4], "Омск": [7, 11]}
            nearest = {city: min(distances) for city, distances in cities.items()}
            for city in sorted(nearest):
                print(f"{city}: {nearest[city]} минут")
            """,
            """
            from collections import deque

            # срочные заявки ставим впереди остальных
            queue = deque([{"topic": "уточнить адрес", "urgent": False}])
            queue.appendleft({"topic": "вызвать мастера", "urgent": True})
            while queue:
                print(queue.popleft()["topic"])
            """,
            """
            # сохраняем кириллицу при подготовке сообщения
            import json

            message = {"авторы": ["Лена", "Яна"], "итог": "готово"}
            payload = json.dumps(message, ensure_ascii=False)
            print(json.loads(payload)["авторы"][0])
            """,
            """
            # у каждой остановки своя последовательность рейсов
            for record in [{"station": "Северная", "times": [8, 11, 17]}]:
                match record:
                    case {"station": station, "times": [first, *later]}:
                        print(f"{station}: {first} и ещё {len(later)} рейса")
            """,
            """
            # в тариф включаем только завершённые поездки
            from decimal import Decimal

            fares = {"город": Decimal("41.50"), "трамвай": Decimal("32.00")}
            trip = ["город", "трамвай", "город"]
            total = sum(fares[leg] for leg in trip)
            print(f"всего заплачено {total:.2f}")
            """
        ],
        [
            """
            from dataclasses import dataclass, field

            @dataclass(slots=True)
            class Expedition:
                # даже у пустого маршрута должен быть свой список
                points: list[str] = field(default_factory=list)

            route = Expedition(["Мост", "Сад"])
            print(" / ".join(route.points))
            """,
            """
            from functools import singledispatch

            @singledispatch
            def describe(value):
                return f"неизвестный тип: {type(value).__name__}"

            @describe.register
            def _(value: list):
                # в списке могут повторяться названия станций
                return f"станций: {len(set(value))}"

            print(describe(["Порт", "Порт", "Маяк"]))
            """,
            """
            from contextlib import contextmanager
            from io import StringIO

            @contextmanager
            def journal():
                with StringIO() as buffer:
                    # делаем снимок до закрытия буфера
                    yield buffer
                    print(buffer.getvalue())

            with journal() as notes:
                notes.write("прибор прогрелся")
            """,
            """
            from enum import Enum, unique

            @unique
            class Check(Enum):
                NEW = "новая"
                READY = "готова"

            def promote(queue: dict[str, Check], key: str):
                # обновляем только существующую проверку
                if queue.get(key) is Check.NEW:
                    queue[key] = Check.READY

            queue = {"сверка показаний": Check.NEW}
            promote(queue, "сверка показаний")
            print(queue["сверка показаний"].value)
            """,
            """
            from contextlib import asynccontextmanager
            import asyncio

            # закрываем журнал даже при ошибке
            @asynccontextmanager
            async def session():
                print("открываем журнал")
                try:
                    yield []
                finally:
                    print("журнал закрыт")

            async def run():
                async with session() as notes:
                    notes.append("сверка завершена")
                    print(f"{notes[0]!r}")

            asyncio.run(run())
            """
        ]
    ];

    private static string[][] AdditionalNumPy() =>
    [
        [
            "from numpy import zeros\n\nprint(zeros(int(True)))",
            "from numpy import eye\n\nprint(eye(int(True)))",
            "from numpy import ndim\nfrom numpy import arange\n\nprint(ndim(arange(int(True))))",
            "from numpy import flip\nfrom numpy import arange\n\nprint(flip(arange(int(True))))",
            "from numpy import sort\nfrom numpy import arange\n\nprint(sort(arange(int(True))))",
            "from numpy import unique\nfrom numpy import asarray\n\nprint(unique(asarray(tuple())))",
            "from numpy import ravel\nfrom numpy import asarray\n\nprint(ravel(asarray(tuple())))"
        ],
        [
            """
            import numpy as np

            grid = np.arange(12).reshape(3, 4)
            cells = grid[1:, ::2]
            print({"sample": cells.tolist(), "shape": cells.shape})
            """,
            """
            import numpy as np

            samples = np.array([3.2, np.nan, 7.1, np.nan])
            mask = np.isfinite(samples)
            summary = {"valid": samples[mask].mean(), "missing": (~mask).sum()}
            print(summary)
            """,
            """
            import numpy as np

            labels = np.array(["oak", "elm", "elm", "oak"])
            species, indexes = np.unique(labels, return_inverse=True)
            totals = np.bincount(indexes, weights=[2, 4, 3, 8])
            print({name: totals[index] for index, name in enumerate(species)})
            """,
            """
            import numpy as np

            grid = np.array([[1, 2], [3, 5]])
            scale = np.array([2, 4])[:, None]
            print({"scaled": (grid * scale).tolist()})
            """,
            """
            import numpy as np

            minute = np.arange(5)
            readings = np.interp(minute, [0, 2, 4], [18, 19, 17])
            print({"middle": readings[1:-1].round(1).tolist()})
            """
        ],
        [
            """
            import numpy as np

            @np.vectorize
            def band(value: float):
                return "warm" if value >= 18 else "cool"

            temperatures = np.array([12, 20, 17, 26])
            values, totals = np.unique(band(temperatures), return_counts=True)
            print(dict(zip(values, totals)))
            """,
            """
            from dataclasses import dataclass
            import numpy as np

            @dataclass(frozen=True)
            class Line:
                slope: float
                intercept: float

            coords = np.array([[0, 1], [1, 3], [2, 5]])
            fit = Line(*np.polyfit(coords[:, 0], coords[:, 1], deg=1))
            print(f"{fit.slope:.2f}, {fit.intercept:.2f}")
            """,
            """
            from contextlib import contextmanager
            from io import StringIO
            import numpy as np

            @contextmanager
            def table(text):
                with StringIO(text) as stream:
                    yield np.loadtxt(stream, delimiter=",")

            with table("1,1\n2,3\n5,8") as array:
                print(np.cov(array[:, :2], rowvar=False))
            """,
            """
            import numpy as np

            class Weights:
                @staticmethod
                def normalize(block: np.ndarray) -> np.ndarray:
                    uniform = np.full_like(block, 1 / block.shape[-1], dtype=float)
                    totals = block.sum(axis=-1, keepdims=True)
                    return np.divide(block, totals, out=uniform, where=totals != 0)

            print(Weights.normalize(np.array([[0, 0], [1, 3]])))
            """,
            """
            from functools import lru_cache
            import numpy as np

            @lru_cache(maxsize=8)
            def orbit(points: int) -> tuple:
                angles = np.linspace(0, 2 * np.pi, points, endpoint=False)
                return tuple(zip(np.cos(angles), np.sin(angles)))

            print(np.asarray(orbit(6)).round(2)[[0, 3]])
            """
        ]
    ];

    private static string[][] AdditionalMatplotlib() =>
    [
        [
            "from matplotlib import colors as palette\n\ndef inspect(module):\n    if module:\n        print(type(module))\n\ninspect(palette)",
            "from matplotlib import rcParamsDefault\n\nfor option in sorted(rcParamsDefault):\n    print(rcParamsDefault and option)\n    break",
            "from matplotlib import rcdefaults\nfrom matplotlib import rcParams\n\nrcdefaults()\nfor name in sorted(rcParams):\n    print(name)\n    break",
            "from matplotlib import colormaps\n\nassert bool(tuple(colormaps))\nprint(next(iter(colormaps)))",
            "from matplotlib import colormaps\n\nfor name in reversed(tuple(colormaps)):\n    if name:\n        print(name)\n        break",
            "from matplotlib import MatplotlibDeprecationWarning\n\ntry:\n    raise MatplotlibDeprecationWarning()\nexcept Warning as notice:\n    print(type(notice))",
            "from matplotlib import interactive\n\nif bool():\n    interactive(True)\nelse:\n    interactive(False)"
        ],
        [
            """
            from matplotlib import pyplot as plt

            fig, ax = plt.subplots()
            data = {"minute": [0, 5, 10, 15], "value": [2, 7, 5, 8]}
            ax.step(data["minute"], data["value"], where="post")
            ax.set(xlabel="Minute", ylabel="Queue")
            plt.close(fig)
            """,
            """
            from matplotlib import pyplot as plt

            fig, ax = plt.subplots()
            data = {"sample": [2, 3, 3, 4, 4, 4, 5, 6]}
            ax.hist(data["sample"], bins=[1, 3, 5, 7], color="teal")
            ax.set_title("Response time")
            plt.close(fig)
            """,
            """
            from matplotlib import pyplot as plt

            fig, axes = plt.subplots(1, 2)
            axes[0].imshow([[0, 4], [3, 2]], cmap="magma")
            axes[1].bar(*zip(*{"east": 4, "west": 8}.items()))
            fig.tight_layout()
            plt.close(fig)
            """,
            """
            from matplotlib import pyplot as plt

            fig, ax = plt.subplots()
            data = {"label": ["a", "b", "c"], "distance": [5, 2, 8]}
            ax.hlines(data["label"], xmin=0, xmax=data["distance"])
            ax.scatter(data["distance"], data["label"])
            plt.close(fig)
            """,
            """
            from matplotlib import pyplot as plt

            fig, ax = plt.subplots()
            tracks = {"north": [1, 2, 5], "south": [2, 1, 4]}
            for title, values in tracks.items():
                ax.plot(values, label=title, linestyle="--")
            ax.legend(loc="upper left")
            plt.close(fig)
            """
        ],
        [
            """
            from dataclasses import dataclass
            from matplotlib import pyplot as plt

            @dataclass(frozen=True)
            class Sensor:
                name: str
                readings: list[float]

            channel = Sensor("Pressure", [1.01, 0.99, 1.02])
            fig, ax = plt.subplots()
            ax.errorbar(range(3), channel.readings, yerr=0.01, fmt="o")
            ax.set_title(f"{channel.name} [bar]")
            plt.close(fig)
            """,
            """
            from contextlib import contextmanager
            from matplotlib import pyplot as plt

            @contextmanager
            def canvas():
                fig, ax = plt.subplots()
                try:
                    yield ax
                finally:
                    plt.close(fig)

            with canvas() as ax:
                ax.boxplot([[3, 5, 7], [5, 9, 10]], patch_artist=True)
            """,
            """
            from functools import lru_cache
            from matplotlib import pyplot as plt
            from matplotlib.ticker import FuncFormatter

            @lru_cache(maxsize=32)
            def in_seconds(milliseconds, position):
                return f"{milliseconds / 1000:g} s"

            fig, ax = plt.subplots()
            ax.plot([0, 400, 1800], [1, 2, 2])
            ax.xaxis.set_major_formatter(FuncFormatter(in_seconds))
            plt.close(fig)
            """,
            """
            from dataclasses import dataclass
            from matplotlib import pyplot as plt

            @dataclass(frozen=True)
            class Marker:
                xy: tuple[int, int]
                label: str

            point = Marker((3, 7), "local maximum")
            fig, ax = plt.subplots()
            ax.scatter([0, 3, 6], [1, 7, 2])
            ax.annotate(point.label, point.xy, xytext=(3, 5), arrowprops={"arrowstyle": "->"})
            plt.close(fig)
            """,
            """
            from enum import Enum, unique
            from matplotlib import pyplot as plt

            @unique
            class Series(Enum):
                LOW = "#6bdfad"
                HIGH = "#ab82f5"

            fig, ax = plt.subplots()
            ax.stackplot([0, 1, 2], [4, 5, 6], [2, 3, 2],
                         colors=[value.value for value in Series])
            plt.close(fig)
            """,
            """
            from matplotlib import pyplot as plt
            from matplotlib.animation import FuncAnimation

            fig, ax = plt.subplots()
            ax.set(xlim=(0, 10), ylim=(0, 10))
            line, = ax.plot([], [], "o-")

            class Trail:
                @staticmethod
                def draw(frame: int):
                    line.set_data([0, frame], [0, frame ** 0.5])
                    return line,

            animation = FuncAnimation(fig, Trail.draw, frames=range(10), blit=True)
            plt.close(fig)
            """
        ]
    ];
}
