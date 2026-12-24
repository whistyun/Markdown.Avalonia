using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ColorDocument.Avalonia;
using ColorTextBlock.Avalonia;
using NUnit.Framework;
using UnitTest.Base;
using UnitTest.Base.Utils;

namespace UnitTest.CTxt
{
    /// <summary>
    /// Selection behaviour of <see cref="CTextBlock"/> and of the document built on top of it.
    /// <para>
    /// A paragraph that mixes inline elements (italic / bold / strike / inline code) is split
    /// into several runs, and every run owns its own geometry. The selection start/end have to
    /// be converted with the offset in the text, and the text of a run must be taken with the
    /// offset inside that run - mixing the two up garbles the copied text and the highlight.
    /// </para>
    /// </summary>
    public class SelectionTests : UnitTestBase
    {
        /// <summary>The document used in the note card of the host application.</summary>
        private const string SampleDocument =
            "# Markdown format test\n" +
            "\n" +
            "This is a paragraph with *italic*, **bold**, ***bold italic***, ~~strike~~ and `code`.\n" +
            "\n" +
            "## Section one\n" +
            "\n" +
            "### Level three\n" +
            "\n" +
            "#### Level four\n" +
            "\n" +
            "##### Level five";

        /// <summary>
        /// The font of the tests. A font of the repository is used instead of the font of the
        /// system, so that the metrics of the text - and with them the place of the highlight -
        /// do not depend on the fonts that happen to be installed.
        /// </summary>
        private static readonly FontFamily TestFont =
            new(new Uri("avares://UnitTest.CTxt/Assets/Fonts/ume-ugo4.ttf"), "Ume UI Gothic");

        /// <summary>The colour of the highlight, so that it can be told apart from everything else.</summary>
        private static readonly IBrush HighlightBrush = Brushes.Magenta;

        /// <summary>Builds a text block made of several runs: plain + bold + italic + code.</summary>
        private static CTextBlock CreateMultiRunText()
        {
            CTextBlock block = new();
            block.Content.Add(new CRun { Text = "AAA" });
            block.Content.Add(new CBold(new CInline[] { new CRun { Text = "BBB" } }));
            block.Content.Add(new CItalic(new CInline[] { new CRun { Text = "CCC" } }));
            block.Content.Add(new CCode(new CInline[] { new CRun { Text = "DDD" } }));
            return block;
        }

        /// <summary>Puts the control on a window so that it is really laid out.</summary>
        private static Window Arrange(Control control)
        {
            TextElement.SetFontFamily(control, TestFont);

            Window window = new() { Width = 400, Height = 600, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            return window;
        }

        [Test]
        [RunOnUI]
        public void SelectingTheWholeBlockReturnsTheWholeText()
        {
            CTextBlock block = CreateMultiRunText();
            Window window = Arrange(block);
            try
            {
                block.Select(block.GetBegin(), block.GetEnd());

                Assert.That(block.GetSelectedText(), Is.EqualTo("AAABBBCCCDDD"));
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        [RunOnUI]
        public void SelectingTheWholeBlockBackwardsReturnsTheWholeText()
        {
            CTextBlock block = CreateMultiRunText();
            Window window = Arrange(block);
            try
            {
                // The end comes first: the selection must still cover the same text.
                block.Select(block.GetEnd(), block.GetBegin());

                Assert.That(block.GetSelectedText(), Is.EqualTo("AAABBBCCCDDD"));
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        [RunOnUI]
        public void TheSelectionIsRendered()
        {
            CTextBlock block = CreateMultiRunText();
            Window window = Arrange(block);
            try
            {
                int width = (int)Math.Ceiling(block.Bounds.Width);
                int height = (int)Math.Ceiling(block.Bounds.Height);
                Assert.That(width, Is.GreaterThan(0));
                Assert.That(height, Is.GreaterThan(0));

                // The text is painted over the highlight, the strokes hide most of it. Making the
                // text transparent shows the highlight as it is.
                MakeTextTransparent(block);

                block.Select(block.GetBegin(), block.GetEnd());
                Dispatcher.UIThread.RunJobs();

                bool[] columns = HighlightedColumns(block, width, height);

                Assert.That(columns.Any(x => x), Is.True, "The selection should be painted");
                AssertNoHoles(columns, "the selection has holes");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Dragging over the whole document has to select every block, including the
        /// paragraph that sits between the headings.
        /// </summary>
        [Test]
        [RunOnUI]
        public void DraggingOverTheDocumentSelectsEveryBlock()
        {
            DocumentElement document = new Markdown.Avalonia.Markdown().TransformElement(SampleDocument);

            Window window = Arrange(document.Control);
            try
            {
                List<DocumentElement> children = document.Children.ToList();
                Assert.That(children.Count, Is.EqualTo(6), "six block elements");

                Rect first = children[0].GetRect(document.Control);
                Rect last = children[4].GetRect(document.Control);

                // Start at the beginning of the level one heading, end behind the text of the
                // level four heading, so that both of them are selected completely.
                document.Select(new Point(0, first.Top), new Point(last.Right + 5, last.Top + 1));
                Dispatcher.UIThread.RunJobs();

                string selected = document.GetSelectedText();

                Assert.That(selected, Does.Contain("Markdown format test"), $"selected: {selected}");
                Assert.That(selected, Does.Contain("This is a paragraph"), $"selected: {selected}");
                Assert.That(selected, Does.Contain("Section one"), $"selected: {selected}");
                Assert.That(selected, Does.Contain("Level three"), $"selected: {selected}");
                Assert.That(selected, Does.Contain("Level four"), $"selected: {selected}");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Every run of a selected paragraph has to be painted as selected.
        /// <para>
        /// This is the case that broke in the host application: the paragraph was selected and
        /// copied, but the highlight had holes in it, so it looked as if the text could not be
        /// selected at all.
        /// </para>
        /// </summary>
        [Test]
        [RunOnUI]
        public void EveryRunOfTheSelectedParagraphIsPainted()
        {
            DocumentElement document = new Markdown.Avalonia.Markdown().TransformElement(SampleDocument);

            Window window = Arrange(document.Control);
            try
            {
                List<DocumentElement> children = document.Children.ToList();

                Rect first = children[0].GetRect(document.Control);
                Rect last = children[4].GetRect(document.Control);

                CTextBlock paragraph = (CTextBlock)children[1].Control;

                int width = (int)Math.Ceiling(paragraph.Bounds.Width);
                int height = (int)Math.Ceiling(paragraph.Bounds.Height);
                Assert.That(width, Is.GreaterThan(0));
                Assert.That(height, Is.GreaterThan(0));

                // The right edge of the text, measured while the text is still visible.
                int textRight = LastInkColumn(Render(paragraph, width, height), width, height);
                Assert.That(textRight, Is.GreaterThan(0), "the text should be painted");

                MakeTextTransparent(paragraph);

                document.Select(new Point(0, first.Top), new Point(last.Right + 5, last.Top + 1));
                Dispatcher.UIThread.RunJobs();

                bool[] columns = HighlightedColumns(paragraph, width, height);

                Assert.That(columns.Any(x => x), Is.True, "the paragraph should be painted as selected");
                AssertNoHoles(columns, "the paragraph is not painted completely");

                // The highlight has to reach the end of the paragraph: a highlight that stops
                // before the last run looks like a paragraph that cannot be selected.
                int highlightRight = Array.LastIndexOf(columns, true);
                Assert.That(highlightRight, Is.GreaterThanOrEqualTo(textRight - 6),
                    $"the highlight stops at {highlightRight} but the text goes on to {textRight}");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// A run with its own background (inline code) must not hide the selection.
        /// </summary>
        [Test]
        [RunOnUI]
        public void TheBackgroundOfARunDoesNotHideTheSelection()
        {
            CTextBlock block = new();
            block.Content.Add(new CRun { Text = "before " });
            block.Content.Add(new CCode(new CInline[] { new CRun { Text = "code" } })
            {
                Background = Brushes.LightGray,
            });
            block.Content.Add(new CRun { Text = " after" });

            Window window = Arrange(block);
            try
            {
                int width = (int)Math.Ceiling(block.Bounds.Width);
                int height = (int)Math.Ceiling(block.Bounds.Height);
                Assert.That(width, Is.GreaterThan(0));
                Assert.That(height, Is.GreaterThan(0));

                MakeTextTransparent(block);

                block.Select(block.GetBegin(), block.GetEnd());
                Dispatcher.UIThread.RunJobs();

                bool[] columns = HighlightedColumns(block, width, height);

                Assert.That(columns.Any(x => x), Is.True, "the selection should be painted");
                AssertNoHoles(columns, "the background of a run hides the selection");
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// A run that wraps over two lines must not duplicate its text in the selection.
        /// </summary>
        [Test]
        [RunOnUI]
        public void SelectingARunThatWrapsDoesNotDuplicateTheText()
        {
            CTextBlock block = new();
            block.Content.Add(new CRun { Text = new string('x', 120) });

            Window window = new() { Width = 100, Height = 200, Content = block };
            TextElement.SetFontFamily(block, TestFont);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                block.Select(block.GetBegin(), block.GetEnd());

                Assert.That(block.GetSelectedText(), Is.EqualTo(new string('x', 120)));
            }
            finally
            {
                window.Close();
            }
        }

        /// <summary>
        /// Makes the text of the block transparent, so that the highlight is not hidden by the
        /// strokes of the glyphs. Returns the number of the nodes that were changed.
        /// </summary>
        private static int MakeTextTransparent(CTextBlock block)
        {
            int count = 0;

            foreach (CInline inline in block.Content)
            {
                count += MakeTextTransparent(inline);
            }

            return count;
        }

        /// <summary>
        /// Makes the text of an inline node - and of the nodes below it - transparent.
        /// </summary>
        private static int MakeTextTransparent(CInline inline)
        {
            inline.Foreground = Brushes.Transparent;

            int count = 1;

            if (inline is CSpan span)
            {
                foreach (CInline child in span.Content)
                {
                    count += MakeTextTransparent(child);
                }
            }

            return count;
        }

        /// <summary>
        /// The columns that are painted with the highlight.
        /// </summary>
        private static bool[] HighlightedColumns(CTextBlock block, int width, int height)
        {
            block.SelectionBrush = HighlightBrush;

            return HighlightedColumns(Render(block, width, height), width, height);
        }

        /// <summary>
        /// The columns that are painted with the highlight.
        /// </summary>
        private static bool[] HighlightedColumns(byte[] pixels, int width, int height)
        {
            bool[] columns = new bool[width];

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    if (pixels[i + 3] < 40) continue;

                    if (pixels[i] > 180 && pixels[i + 1] < 90 && pixels[i + 2] > 180)
                    {
                        columns[x] = true;
                    }
                }
            }

            return columns;
        }

        /// <summary>
        /// The last column that holds something that was painted.
        /// </summary>
        private static int LastInkColumn(byte[] pixels, int width, int height)
        {
            int last = -1;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int i = (y * width + x) * 4;
                    if (pixels[i + 3] >= 40)
                    {
                        last = Math.Max(last, x);
                    }
                }
            }

            return last;
        }

        /// <summary>
        /// Renders the control into a bitmap.
        /// <para>
        /// The control is drawn directly instead of taking a screenshot of the visual tree: the
        /// frame of the visual tree is the one of the last layout pass and can be out of date.
        /// </para>
        /// </summary>
        private static byte[] Render(CTextBlock block, int width, int height)
        {
            RenderTargetBitmap bitmap = new(new PixelSize(width, height), new Vector(96, 96));

            using (DrawingContext context = bitmap.CreateDrawingContext())
            {
                block.Render(context);
            }

            int stride = width * 4;
            int size = stride * height;
            byte[] bytes = new byte[size];

            IntPtr buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
            try
            {
                bitmap.CopyPixels(new PixelRect(0, 0, width, height), buffer, size, stride);
                System.Runtime.InteropServices.Marshal.Copy(buffer, bytes, 0, size);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
            }

            return bytes;
        }

        /// <summary>
        /// The highlight must not have holes: every column between the first and the last
        /// highlighted one has to be highlighted as well.
        /// </summary>
        private static void AssertNoHoles(bool[] columns, string message)
        {
            int first = Array.IndexOf(columns, true);
            int last = Array.LastIndexOf(columns, true);

            Assert.That(first, Is.GreaterThanOrEqualTo(0), $"nothing is highlighted: {message}");

            for (int x = first; x <= last; x++)
            {
                Assert.That(columns[x], Is.True, $"the highlight has a hole at column {x}: {message}");
            }
        }
    }
}
