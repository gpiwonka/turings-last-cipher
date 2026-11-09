using TuringsLastCipher.Core.Ciphers;
using TuringsLastCipher.Core.Scenes;

namespace TuringsLastCipher.Core.Tests;

/// <summary>
/// Checks the real <c>content/scenes/story.json</c>, not a fixture. The server validates it at
/// startup, but only a test catches a broken scene before it is published.
/// </summary>
public class ShippedStoryTests
{
    private static Story Load()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "content", "scenes", "story.json");
            if (File.Exists(path)) return StoryJson.Parse(File.ReadAllText(path));
        }
        throw new FileNotFoundException("content/scenes/story.json not found above the test binaries.");
    }

    [Fact]
    public void ShippedStoryValidates() => Assert.Empty(Load().Validate());

    [Fact]
    public void EveryPuzzleAcceptsItsOwnPlaintext()
    {
        Story story = Load();
        foreach (Puzzle puzzle in Reachable(story).Select(s => s.Puzzle).OfType<Puzzle>())
        {
            Assert.True(puzzle.IsSolvedBy(puzzle.Plaintext), puzzle.Id);
            Assert.NotEqual(puzzle.Plaintext, puzzle.Ciphertext);
        }
    }

    [Fact]
    public void EveryChapterIsReachedAndTheStoryEnds()
    {
        List<Scene> path = Reachable(Load());
        Assert.Equal([1, 2, 3, 4], path.Select(s => s.Chapter).Distinct().Order());
        Assert.True(path[^1].IsEnding);
    }

    /// <summary>
    /// The Enigma puzzles are solved by dialling start positions, so the narration must name the
    /// letters the player needs. A typo there leaves the puzzle with no path to its answer.
    /// </summary>
    [Theory]
    [InlineData("ch2_enigma", "B · L · E")]
    [InlineData("ch2_crib", "K and T")]
    public void EnigmaNarrationNamesTheDialledWheels(string sceneId, string letters)
    {
        Scene scene = Load().Get(sceneId);
        EnigmaSettings settings = scene.Puzzle!.Cipher.Enigma!;
        string named = string.Concat(settings.Positions.Take(letters.Count(char.IsUpper)).Select(p => (char)('A' + p)));

        Assert.Contains(letters, scene.Text);
        Assert.Equal(new string(letters.Where(char.IsUpper).ToArray()), named);
    }

    /// <summary>Follows the first choice or the puzzle's next scene from the start to the end.</summary>
    private static List<Scene> Reachable(Story story)
    {
        var path = new List<Scene>();
        for (Scene? scene = story.Get(story.StartId); scene is not null && path.Count < 100;)
        {
            path.Add(scene);
            string? next = scene.Puzzle?.Next ?? scene.Options.FirstOrDefault()?.Next;
            scene = next is null ? null : story.Get(next);
        }
        return path;
    }
}
