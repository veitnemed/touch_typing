"""Night Express reveals its notebook stages and places the invoice last."""
import unittest
from types import SimpleNamespace
import cairo
from night_express import ExpressCanvas


class NotebookTests(unittest.TestCase):
    def render(self, solved, count=7, finished=False, selected=None, height=2000):
        cells = [{'code': 'cell_' + str(i), 'output': 'output_' + str(i), 'execution': 1} for i in range(count)]
        invoice = {'order': 12, 'firstOrder': 11, 'firstTrain': 7, 'firstCity': 'Чикаго', 'firstQuantity': 2, 'firstTime': '01:00'}
        owner = SimpleNamespace(state={'solved': solved, 'finished': finished, 'notebook': {
            'cells': cells, 'firstQuantityLabel': 'посылки', 'selected': min(solved, count-1) if selected is None else selected, 'invoice': invoice if finished else None}},
            demo_state=None, notebook_scroll=0, notebook_max_scroll=0, notebook_signature=None,
            select_cell=lambda *_: None)
        context = cairo.Context(cairo.ImageSurface(cairo.FORMAT_ARGB32, 800, 2000))
        labels = []
        def label(_x, _y, value, *_args, **_kwargs): labels.append(str(value))
        ExpressCanvas.notebook(SimpleNamespace(owner=owner), context, 800, height, 0, 0,
                               lambda *_: None, label, lambda *_: None, lambda *_: None)
        return ' '.join(labels)

    def test_new_target_visible_after_sixth_cell(self):
        labels = self.render(6, selected=5, height=400)
        self.assertIn('output_5', labels)
        self.assertIn('cell_6', labels)

    def test_reveals_one_stage_at_a_time_and_final_invoice(self):
        for solved, visible in ((0,3), (2,3), (3,4), (4,5), (5,6), (6,7)):
            labels = self.render(solved)
            for i in range(7):
                self.assertEqual('cell_' + str(i) in labels, i < visible, (solved, i))
        final = self.render(7, finished=True)
        self.assertIn('Первая партия: №11', final)
        self.assertIn('2 посылки', final)
        self.assertIn('Обе партии в пути', final)
        self.assertIn('Накладная №12', final)
        self.assertIn('Накладная №12', self.render(4, count=4, finished=True))

if __name__ == '__main__':
    unittest.main()
