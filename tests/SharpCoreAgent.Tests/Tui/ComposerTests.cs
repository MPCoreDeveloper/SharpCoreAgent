using SharpCoreAgent.Cli.Tui;
using Xunit;

namespace SharpCoreAgent.Tests.Tui;

/// <summary>
/// The composer is the one place keystrokes become text, so its invariants are asserted with a key script:
/// the caret is always inside the buffer, a selection never inverts, and undo returns exactly what redo left.
/// </summary>
public sealed class ComposerTests
{
    [Fact]
    public void TypingAppendsAtTheCaret()
    {
        var composer = new Composer();

        composer.Insert("fix");
        composer.Insert(" the test");

        Assert.Equal("fix the test", composer.Text);
        Assert.Equal(composer.Length, composer.Cursor);
    }

    [Fact]
    public void TypingReplacesTheSelection()
    {
        var composer = new Composer();
        composer.SetText("hello");
        composer.MoveHome();
        composer.MoveRight(extend: true);
        composer.MoveRight(extend: true);

        composer.Insert("X");

        Assert.Equal("Xllo", composer.Text);
        Assert.Equal(1, composer.Cursor);
        Assert.False(composer.HasSelection);
    }

    [Fact]
    public void BackspaceAndDeleteStopAtTheEdges()
    {
        var composer = new Composer();
        composer.Backspace();
        composer.Delete();
        Assert.Equal(string.Empty, composer.Text);

        composer.Insert("ab");
        composer.Backspace();
        Assert.Equal("a", composer.Text);

        composer.MoveHome();
        composer.Delete();
        Assert.Equal(string.Empty, composer.Text);
    }

    [Fact]
    public void DeleteWordBackwardRemovesTheWholeWord()
    {
        var composer = new Composer();
        composer.Insert("fix the failing test");

        composer.DeleteWordBackward();

        Assert.Equal("fix the failing ", composer.Text);
    }

    [Fact]
    public void UndoAndRedoWalkTheSameStates()
    {
        var composer = new Composer();
        composer.SetText("abc");
        composer.Insert("d");
        composer.Backspace();

        Assert.Equal("abc", composer.Text);

        composer.Undo();
        Assert.Equal("abcd", composer.Text);
        composer.Undo();
        Assert.Equal("abc", composer.Text);

        composer.Redo();
        Assert.Equal("abcd", composer.Text);
    }

    [Fact]
    public void ANewEditClearsTheRedoStack()
    {
        var composer = new Composer();
        composer.Insert("a");
        composer.Undo();
        Assert.True(composer.CanRedo);

        composer.Insert("b");

        Assert.False(composer.CanRedo);
        Assert.Equal("b", composer.Text);
    }

    [Fact]
    public void UpAndDownKeepTheColumnWhereTheLineAllows()
    {
        var composer = new Composer();
        composer.SetText("one\ntwo\nthree");

        composer.MoveUp();
        Assert.Equal(7, composer.Cursor);

        composer.MoveUp();
        Assert.Equal(3, composer.Cursor);

        composer.MoveDown();
        Assert.Equal(7, composer.Cursor);
    }

    [Fact]
    public void HomeAndEndStayOnTheLine()
    {
        var composer = new Composer();
        composer.SetText("one\ntwo");

        composer.MoveHome();
        Assert.Equal(4, composer.Cursor);

        composer.MoveEnd();
        Assert.Equal(7, composer.Cursor);
    }

    [Fact]
    public void AWordMotionSkipsWhitespaceAndLandsOnBoundaries()
    {
        var composer = new Composer();
        composer.SetText("fix the failing test");
        composer.MoveHome();

        composer.MoveWordRight();
        Assert.Equal(3, composer.Cursor);

        composer.MoveWordLeft();
        Assert.Equal(0, composer.Cursor);
    }

    [Fact]
    public void ASmallPasteIsInsertedWhole()
    {
        var composer = new Composer();

        var marker = composer.Paste("a pasted line");

        Assert.Null(marker);
        Assert.Equal("a pasted line", composer.Text);
    }

    [Fact]
    public void ALargePasteBecomesOneMarkerAndExpandsOnDemand()
    {
        var composer = new Composer();
        var large = new string('x', 2_500);

        var marker = composer.Paste(large);

        Assert.NotNull(marker);
        Assert.Contains("2,500 chars", marker, StringComparison.Ordinal);
        Assert.Equal(marker, composer.Text);
        Assert.DoesNotContain("xxxx", composer.Text, StringComparison.Ordinal);
        Assert.Contains(large, composer.ExpandedText, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePrefixIsTheTokenUnderTheCaret()
    {
        var composer = new Composer();
        composer.Insert("look at @src/Car");

        Assert.Equal("@src/Car", composer.CompletionPrefix);

        composer.MoveLeft();
        Assert.Equal("@src/Ca", composer.CompletionPrefix);
    }

    [Fact]
    public void TheCompleterSeesThePrefixAndItsAnswerIsReturned()
    {
        var composer = new Composer();
        composer.Insert("open @src/");

        var items = composer.Complete(new FixedCompleter());

        var item = Assert.Single(items);
        Assert.Equal("@src/Program.cs", item.Text);
        Assert.Empty(composer.Complete(null));
    }

    [Fact]
    public void TheNullCompleterOffersNothing()
    {
        Assert.Empty(NullCompleter.Instance.Complete("@src/"));
        Assert.Same(NullCompleter.Instance, NullCompleter.Instance);
    }

    [Fact]
    public void EdgesAndEmptyStacksAreNoOps()
    {
        var composer = new Composer();
        composer.Undo();
        composer.Redo();
        composer.MoveLeft();
        composer.MoveRight();
        composer.MoveUp();
        composer.MoveDown();
        composer.DeleteWordBackward();

        Assert.Equal(string.Empty, composer.Text);
        Assert.Equal(0, composer.Cursor);
        Assert.False(composer.CanUndo);
        Assert.False(composer.CanRedo);

        composer.Insert("ab");
        composer.MoveHome();
        composer.MoveLeft();
        composer.Delete();
        composer.MoveRight();
        Assert.Equal(1, composer.Cursor);
    }

    [Fact]
    public void ClearEmptiesTheBufferAndForgetsThePaste()
    {
        var composer = new Composer();
        var large = new string('y', 2_500);
        composer.Paste(large);
        composer.Insert("after");

        composer.Clear();

        Assert.Equal(string.Empty, composer.Text);
        Assert.Equal(string.Empty, composer.ExpandedText);
        Assert.Equal(0, composer.Cursor);
    }

    [Fact]
    public void DeleteWordBackwardCollapsesASelectionInstead()
    {
        var composer = new Composer();
        composer.SetText("one two");
        composer.SelectAll();

        composer.DeleteWordBackward();

        Assert.Equal(string.Empty, composer.Text);
    }

    private sealed class FixedCompleter : ICompleter
    {
        public IReadOnlyList<CompletionItem> Complete(string prefix) =>
            prefix.EndsWith('/')
                ? [new CompletionItem(prefix + "Program.cs", "src")]
                : [];
    }
}

/// <summary>
/// Layout and history complete the composer: what the region shows, and what Up and Ctrl+R bring back.
/// </summary>
public sealed class ComposerLayoutAndHistoryTests
{
    [Fact]
    public void AWideLineWrapsAndTheCaretFollowsIt()
    {
        var composer = new Composer();
        composer.SetText("abcdefgh");

        var layout = composer.Layout(width: 5);

        Assert.Equal(2, layout.TotalRows);
        Assert.Equal(["abcde", "fgh"], layout.Lines);
        Assert.Equal(1, layout.CursorRow);
        Assert.Equal(3, layout.CursorColumn);
    }

    [Fact]
    public void AShortRegionScrollsSoTheCaretStaysVisible()
    {
        var composer = new Composer();
        composer.SetText("first line\nsecond line\nthird line");

        var layout = composer.Layout(width: 12, maxRows: 2);

        Assert.Equal(3, layout.TotalRows);
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(1, layout.ScrollRow);
        Assert.Equal(1, layout.CursorRow);
    }

    [Fact]
    public void TheComposerNeverAsksForMoreThanSevenRows()
    {
        var composer = new Composer();
        composer.SetText(string.Join('\n', Enumerable.Range(0, 40).Select(index => $"line {index}")));

        Assert.Equal(7, composer.Layout(width: 40, maxRows: 20).Lines.Count);
    }

    [Fact]
    public void SeededKeySequencesKeepTheInvariants()
    {
        var composer = new Composer();
        var random = new Random(20261216);

        for (var step = 0; step < 800; step++)
        {
            switch (random.Next(11))
            {
                case 0: composer.Insert("a"); break;
                case 1: composer.Insert("\n"); break;
                case 2: composer.Backspace(); break;
                case 3: composer.Delete(); break;
                case 4: composer.MoveLeft(random.Next(2) == 1); break;
                case 5: composer.MoveRight(random.Next(2) == 1); break;
                case 6: composer.MoveUp(random.Next(2) == 1); break;
                case 7: composer.MoveDown(random.Next(2) == 1); break;
                case 8: composer.Undo(); break;
                case 9: composer.Redo(); break;
                default: composer.MoveHome(); break;
            }

            Assert.InRange(composer.Cursor, 0, composer.Length);
            var (start, length) = composer.Selection;
            Assert.InRange(start, 0, composer.Length);
            Assert.InRange(length, 0, composer.Length - start);
            Assert.NotNull(composer.Text);
        }
    }

    [Fact]
    public void HistoryDeduplicatesCapsAndKeepsTheDraft()
    {
        var history = new ComposerHistory(capacity: 3);
        history.Add("one");
        history.Add("two");
        history.Add("two");
        history.Add("three");
        history.Add("four");

        Assert.Equal(3, history.Count);
        Assert.Equal("four", history.Previous("a draft"));
        Assert.Equal("three", history.Previous("a draft"));
        Assert.Equal("two", history.Previous("a draft"));
        Assert.Equal("two", history.Previous("a draft"));
        Assert.Equal("three", history.Next());
        Assert.Equal("four", history.Next());
        Assert.Equal("a draft", history.Next());
        Assert.Null(history.Next());
    }

    [Fact]
    public void HistorySearchIsNewestFirstAndCaseInsensitive()
    {
        var history = new ComposerHistory();
        history.Add("fix the failing test");
        history.Add("add a test");
        history.Add("Fix docs");

        var matches = history.Search("fix");

        Assert.Equal(["Fix docs", "fix the failing test"], matches);
    }

    [Fact]
    public void BlankAndTrailingWhitespacePromptsAreNotStored()
    {
        var history = new ComposerHistory();
        history.Add("   ");
        history.Add("  run the tests  ");

        Assert.Equal(1, history.Count);
        Assert.Equal(["run the tests"], history.Search(string.Empty));
    }
}

