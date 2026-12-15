"""Express lays out the real notebook, including future cells and invoices."""
import unittest
from types import SimpleNamespace
import cairo
from night_express import ExpressCanvas


class Layout:
    def __init__(self, text): self.text = text
    def set_font_description(self, _font): pass
    def set_text(self, text, _length): self.text = text
    def get_text(self): return self.text


class NotebookTests(unittest.TestCase):
    def render(self, solved, count=7, finished=False, stable_ids=False, invoice_id=None):
        cells = [{'id': ('dispatch-' if stable_ids else '') + str(i), 'source': 'cell_' + str(i), 'output': 'output_' + str(i), 'runs': 1} for i in range(count)]
        invoice = {'order': 12, 'firstOrder': 11, 'firstTrain': 7, 'firstCity': 'Чикаго', 'firstQuantity': 2, 'firstTime': '01:00'}
        owner = SimpleNamespace(state={'solved': solved, 'finished': finished, 'notebook': {
            'cells': cells, 'firstQuantityLabel': 'посылки', 'selected': 0, 'invoice': invoice if finished else None,
            'invoiceCellId': invoice_id}},
            demo_state=None, notebook_scroll=0, notebook_max_scroll=0, notebook_hscroll=0,
            notebook_max_hscroll=0, notebook_signature=None, notebook_pointer=lambda *_args, **_kw: None)
        context = cairo.Context(cairo.ImageSurface(cairo.FORMAT_ARGB32, 800, 2000))
        labels = []
        def label(_x, _y, value, *_args, **_kwargs): labels.append(str(value))
        canvas = SimpleNamespace(owner=owner, create_pango_layout=Layout, notebook_text_hits=[], notebook_menu=False)
        ExpressCanvas.notebook(canvas, context, 800, 2000, 0, 0,
                               lambda *_: None, label, lambda *_: None, lambda *_: None)
        return ' '.join(labels)

    def test_cells_do_not_disappear_before_their_turn(self):
        for solved in (0, 2, 4, 6):
            labels = self.render(solved)
            for i in range(7):
                self.assertIn('cell_' + str(i), labels)

    def test_final_invoice(self):
        final = self.render(7, finished=True)
        for value in ('Первая партия: №11', '2 посылки', 'Обе партии в пути', 'Накладная №12'):
            self.assertIn(value, final)
        self.assertIn('Накладная №12', self.render(4, count=4, finished=True))
        shifted = self.render(7, count=8, finished=True, stable_ids=True)
        self.assertLess(shifted.index('Накладная №12'), shifted.index('cell_7'))
        arbitrary = self.render(7, count=8, finished=True, stable_ids=True, invoice_id='dispatch-3')
        self.assertLess(arbitrary.index('Накладная №12'), arbitrary.index('cell_4'))

if __name__ == '__main__':
    unittest.main()
