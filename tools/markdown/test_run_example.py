"""Tests for the intentionally small executable-Markdown grammar."""

import unittest

from run_example import MARKER, extract, extract_examples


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

    def test_named_examples_are_isolated_and_continuations_stay_local(self):
        text = ('<!-- lumyte:example id=rectangle -->\n```csharp\nint value = 1;\n```\n'
                + MARKER + '\n```csharp\nConsole.WriteLine(value);\n```\n'
                + '<!-- lumyte:example id=circle -->\n```csharp\nint value = 2;\n```')
        examples = extract_examples(text, 'a.md')
        self.assertEqual(['rectangle', 'circle'], list(examples))
        self.assertIn('int value = 1;', examples['rectangle'])
        self.assertIn('Console.WriteLine(value);', examples['rectangle'])
        self.assertNotIn('int value = 2;', examples['rectangle'])
        self.assertNotIn('Console.WriteLine', examples['circle'])
        self.assertEqual(examples['circle'], extract(text, 'a.md', 'circle'))
        with self.assertRaisesRegex(ValueError, 'select --example'):
            extract(text, 'a.md')
        with self.assertRaisesRegex(ValueError, 'unknown example'):
            extract(text, 'a.md', 'missing')

    def test_duplicate_and_incomplete_example_ids_fail(self):
        block = '<!-- lumyte:example id=circle -->\n```csharp\nint value = 1;\n```\n'
        with self.assertRaisesRegex(ValueError, 'duplicate example id'):
            extract_examples(block + block, 'a.md')
        with self.assertRaisesRegex(ValueError, 'dangling'):
            extract_examples('<!-- lumyte:example id=circle -->', 'a.md')
        with self.assertRaisesRegex(ValueError, 'unknown'):
            extract_examples('<!-- lumyte:example id=../outside -->', 'a.md')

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
