"""Tests for the intentionally small executable-Markdown grammar."""

import unittest

from run_example import MARKER, extract


class ExtractionTests(unittest.TestCase):
    def test_order_shared_scope_and_line_mapping(self):
        text = '# Title\n\n' + MARKER + '\n```csharp\nint value = 1;\n```\n\n' + MARKER + '\n~~~csharp\nConsole.WriteLine(value);\n~~~\n'
        result = extract(text, 'docs/example.md')
        self.assertIn('#line 5 "docs/example.md"\nint value = 1;', result)
        self.assertIn('#line 10 "docs/example.md"\nConsole.WriteLine(value);', result)
        self.assertLess(result.index('int value'), result.index('Console.WriteLine'))

    def test_unmarked_blocks_are_not_executed(self):
        result = extract('```csharp\ninvalid example\n```\n' + MARKER + '\n```csharp\nint value = 1;\n```', 'a.md')
        self.assertNotIn('invalid example', result)

    def test_marker_in_outer_fence_is_not_executed(self):
        text = '````markdown\n' + MARKER + '\n```csharp\ninvalid\n```\n````\n'
        with self.assertRaisesRegex(ValueError, 'no executable blocks'):
            extract(text, 'a.md')

    def test_short_closing_fence_does_not_end_block(self):
        result = extract(MARKER + '\n````csharp\n// code\n```\n````', 'a.md')
        self.assertIn('// code\n```\n#line default', result)

    def test_crlf_and_blank_after_marker(self):
        result = extract(MARKER + '\r\n\r\n```csharp\r\nint x = 1;\r\n```\r\n', 'a.md')
        self.assertIn('#line 4 "a.md"', result)

    def test_reject_invalid_documents(self):
        cases = [('', 'no executable'), (MARKER, 'dangling'),
                 (MARKER + '\n' + MARKER, 'duplicate'),
                 (MARKER + '\ntext', 'must precede'),
                 (MARKER + '\n```python\nx = 1\n```', 'nonempty csharp'),
                 (MARKER + '\n```csharp\n\n```', 'nonempty csharp'),
                 (MARKER + '\n```csharp\nx', 'unclosed'),
                 ('<!-- lumyte:rnu -->', 'unknown'),
                 ('  ' + MARKER, 'unknown'),
                 (MARKER + '\n  ```csharp\nx\n  ```', 'top-level')]
        for text, message in cases:
            with self.subTest(text=text), self.assertRaisesRegex(ValueError, message):
                extract(text, 'a.md')


if __name__ == '__main__':
    unittest.main()
