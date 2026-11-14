import unittest
from live_view import validate_command, annex_b, touch_path


class ProtocolTests(unittest.TestCase):
    def test_fast_drag_has_bounded_intermediate_samples(self):
        self.assertEqual(touch_path(None, (100, 200)), [(100, 200)])
        self.assertEqual(touch_path((100, 200), (200, 200)), [(200, 200)])
        path = touch_path((60000, 0), (0, 65535))
        self.assertEqual(len(path), 12)
        self.assertEqual(path[-1], (0, 65535))
        self.assertTrue(all(0 <= x <= 65535 and 0 <= y <= 65535 for x, y in path))
        self.assertTrue(all(a[0] > b[0] and a[1] < b[1] for a, b in zip(path, path[1:])))

    def test_read_only_rejects_every_input(self):
        for command in ({'op': 'touch', 'type': 'contact', 'x': 1, 'y': 2},
                        {'op': 'key', 'usages': [4]}, {'op': 'paste', 'text': 'a'},
                        {'op': 'copy'}, {'op': 'home'}, {'op': 'release'}):
            with self.assertRaises(ValueError):
                validate_command(command, True)
        self.assertEqual(validate_command({'op': 'stop'}, True), 'stop')

    def test_input_bounds_and_whitelist(self):
        for command in ({'op': 'touch', 'type': 'tap', 'x': 0, 'y': 0},
                        {'op': 'touch', 'type': 'contact', 'x': -1, 'y': 0},
                        {'op': 'touch', 'type': 'release', 'x': 0, 'y': 65536},
                        {'op': 'key', 'usages': [232]}, {'op': 'key', 'usages': [True]},
                        {'op': 'key', 'usages': list(range(17))}, {'op': 'shell'},
                        {'op': 'paste', 'text': 'ñ' * 32769}, []):
            with self.assertRaises(ValueError):
                validate_command(command, False)
        for command in ({'op': 'key', 'usages': []}, {'op': 'paste', 'text': 'áéíóú ñ 😀'},
                        {'op': 'touch', 'type': 'release', 'x': 65535, 'y': 0}):
            self.assertEqual(validate_command(command, False), command['op'])

    def test_hevc_packet_framing(self):
        self.assertEqual(annex_b(b'\0\0\0\2ab\0\0\0\1c'), b'\0\0\0\1ab\0\0\0\1c')
        for payload in (b'\0', b'\0\0\0\0', b'\0\0\0\5ab'):
            with self.assertRaises(ValueError):
                annex_b(payload)


if __name__ == '__main__':
    unittest.main()
