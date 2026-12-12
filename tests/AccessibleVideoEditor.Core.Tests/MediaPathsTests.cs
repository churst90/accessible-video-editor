using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Finding media again. A moved drive or a renamed folder used to lose the
/// project, and saving to a new folder lost every file without a word.
/// </summary>
public class MediaPathsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"ave-media-{Guid.NewGuid():N}");

    public MediaPathsTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_directory, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "media");
        return path;
    }

    private Project InFolder(string folder)
    {
        var project = Project.CreateDefault("Paths");
        project.RootPath = Path.Combine(_directory, folder);
        Directory.CreateDirectory(project.RootPath);
        return project;
    }

    private static Source Linked(Project project, string absolute)
    {
        var source = new Source { Id = Ids.NewSource(), Path = string.Empty };
        MediaPaths.Link(project, source, absolute);
        project.Sources.Add(source);
        return source;
    }

    [Fact]
    public void Media_inside_the_project_is_stored_relative_with_forward_slashes()
    {
        var project = InFolder("project");
        var source = Linked(project, Touch("project", "media", "take.mkv"));

        Assert.Equal("media/take.mkv", source.Path);
        Assert.Equal(Path.Combine(project.RootPath!, "media", "take.mkv"), MediaPaths.Resolve(project, source));
    }

    [Fact]
    public void Media_beside_the_project_is_stored_relative_too()
    {
        var project = InFolder("project");
        var source = Linked(project, Touch("footage", "take.mkv"));

        Assert.Equal("../footage/take.mkv", source.Path);
        Assert.True(File.Exists(MediaPaths.Resolve(project, source)));
    }

    [Fact]
    public void Without_a_project_folder_the_path_stays_absolute()
    {
        var project = Project.CreateDefault("Unsaved");
        var file = Touch("take.mkv");

        Assert.Equal(file, MediaPaths.Store(project, file));
    }

    [Fact]
    public void A_project_moved_with_its_media_still_finds_it()
    {
        var project = InFolder("before");
        var source = Linked(project, Touch("before", "take.mkv"));

        Directory.Move(Path.Combine(_directory, "before"), Path.Combine(_directory, "after"));
        project.RootPath = Path.Combine(_directory, "after");

        Assert.Equal(Path.Combine(_directory, "after", "take.mkv"), MediaPaths.Resolve(project, source));
        Assert.Empty(MediaPaths.Missing(project));
    }

    [Fact]
    public void A_project_folder_moved_on_its_own_finds_media_that_stayed_put()
    {
        var project = InFolder("project");
        var file = Touch("footage", "take.mkv");
        var source = Linked(project, file);

        // The relative path now points at nothing; the last known one still works.
        project.RootPath = InFolder(Path.Combine("deeper", "project")).RootPath;

        Assert.Equal(file, MediaPaths.Resolve(project, source));
        Assert.Empty(MediaPaths.Missing(project));
    }

    [Fact]
    public void A_file_in_neither_place_is_missing_and_resolves_to_where_it_was_expected()
    {
        var project = InFolder("project");
        var source = new Source { Id = Ids.NewSource(), Path = "media/gone.mkv", LastKnownPath = "/nowhere/gone.mkv" };
        project.Sources.Add(source);

        Assert.Equal([source], MediaPaths.Missing(project));
        Assert.Equal(Path.Combine(project.RootPath!, "media", "gone.mkv"), MediaPaths.Resolve(project, source));
    }

    [Fact]
    public void A_path_written_on_Windows_resolves_on_Linux()
    {
        if (OperatingSystem.IsWindows()) return;

        var project = InFolder("project");
        Touch("project", "media", "take.mkv");
        var source = new Source { Id = Ids.NewSource(), Path = @"media\take.mkv" };

        Assert.True(File.Exists(MediaPaths.Resolve(project, source)));
    }

    [Fact]
    public async Task Saving_to_a_new_folder_keeps_every_file_found()
    {
        var project = InFolder("first");
        var file = Touch("first", "take.mkv");
        Linked(project, file);
        await ProjectJson.SaveAsync(project, project.RootPath!);

        var second = Path.Combine(_directory, "elsewhere", "second");
        await ProjectJson.SaveAsync(project, second);

        var reopened = await ProjectJson.LoadAsync(second);
        var source = Assert.Single(reopened.Sources);

        Assert.Equal("../../first/take.mkv", source.Path);
        Assert.Equal(file, MediaPaths.Resolve(reopened, source));
    }

    [Fact]
    public async Task The_first_save_turns_absolute_paths_relative()
    {
        var project = Project.CreateDefault("Unsaved");
        var file = Touch("project", "take.mkv");
        Linked(project, file);

        await ProjectJson.SaveAsync(project, Path.Combine(_directory, "project"));

        Assert.Equal("take.mkv", project.Sources[0].Path);
        Assert.Equal(file, project.Sources[0].LastKnownPath);
    }

    [Fact]
    public void Relinking_finds_each_missing_file_by_name_anywhere_under_the_folder()
    {
        var project = InFolder("project");
        var a = new Source { Id = Ids.NewSource(), Path = "media/a.mkv" };
        var b = new Source { Id = Ids.NewSource(), Path = "media/b.wav" };
        var c = new Source { Id = Ids.NewSource(), Path = "media/c.png" };
        project.Sources.AddRange([a, b, c]);

        var movedA = Touch("drive", "a.mkv");
        var movedB = Touch("drive", "audio", "B.WAV");

        var result = MediaPaths.Relink(project, MediaPaths.Missing(project), MediaPaths.Index(Path.Combine(_directory, "drive")));

        Assert.Equal([a, b], result.Relinked);
        Assert.Equal([c], result.StillMissing);
        Assert.Equal(movedA, MediaPaths.Resolve(project, a));
        Assert.Equal(movedB, MediaPaths.Resolve(project, b));
        Assert.Equal("../drive/a.mkv", a.Path);
        Assert.Equal("found 2 of 3. Still missing c.png. Control Alt M again searches another folder", result.Describe());
    }

    [Fact]
    public void Two_files_of_the_same_name_go_back_to_the_folder_they_came_from()
    {
        var project = InFolder("project");
        var first = new Source { Id = Ids.NewSource(), Path = "shoot/day1/a.mkv" };
        var second = new Source { Id = Ids.NewSource(), Path = "shoot/day2/a.mkv" };
        project.Sources.AddRange([first, second]);

        var day1 = Touch("backup", "day1", "a.mkv");
        var day2 = Touch("backup", "day2", "a.mkv");

        var result = MediaPaths.Relink(project, [first, second], MediaPaths.Index(Path.Combine(_directory, "backup")));

        Assert.Equal(day1, MediaPaths.Resolve(project, first));
        Assert.Equal(day2, MediaPaths.Resolve(project, second));
        Assert.Equal(0, result.Guessed);
    }

    [Fact]
    public void Two_equally_good_matches_are_a_guess_and_say_so()
    {
        var project = InFolder("project");
        var source = new Source { Id = Ids.NewSource(), Path = "media/a.mkv" };
        project.Sources.Add(source);

        var first = Touch("backup", "one", "a.mkv");
        Touch("backup", "two", "a.mkv");

        var result = MediaPaths.Relink(project, [source], MediaPaths.Index(Path.Combine(_directory, "backup")));

        Assert.Equal(first, MediaPaths.Resolve(project, source));
        Assert.Equal(1, result.Guessed);
        Assert.Equal("found a.mkv. One had two files of that name; check it in the media bin", result.Describe());
    }

    [Theory]
    [InlineData(0, 0, "no media is missing")]
    [InlineData(1, 0, "found a.mkv")]
    [InlineData(3, 0, "found all 3")]
    [InlineData(0, 1, "did not find a.mkv in that folder")]
    [InlineData(0, 2, "found none of the 2 files in that folder")]
    [InlineData(1, 2, "found 1 of 3. Still missing a.mkv, a.mkv. Control Alt M again searches another folder")]
    [InlineData(1, 5, "found 1 of 6. Still missing a.mkv, a.mkv, a.mkv and 2 more. Control Alt M again searches another folder")]
    public void The_result_says_what_was_found_and_names_what_was_not(int relinked, int missing, string expected)
    {
        Source One() => new() { Id = Ids.NewSource(), Path = "media/a.mkv" };

        var result = new RelinkResult(
            [.. Enumerable.Range(0, relinked).Select(_ => One())],
            [.. Enumerable.Range(0, missing).Select(_ => One())]);

        Assert.Equal(expected, result.Describe());
    }

    [Fact]
    public void Several_guesses_are_counted()
    {
        var result = new RelinkResult([new Source { Id = Ids.NewSource(), Path = "a.mkv" }, new Source { Id = Ids.NewSource(), Path = "b.mkv" }], [], Guessed: 2);

        Assert.Equal("found all 2. 2 had two files of that name; check them in the media bin", result.Describe());
    }

    [Fact]
    public void Names_written_on_Windows_are_spoken_as_the_file_name_alone()
    {
        var source = new Source { Id = Ids.NewSource(), Path = @"C:\Users\me\clip.mp4" };

        Assert.Equal("clip.mp4", MediaPaths.FileName(source));
        Assert.Equal("Choose a folder to search for clip.mp4", MediaPaths.SearchTitle([source]));
        Assert.Equal("clip.mp4 is missing. Control Alt M looks for it", MediaPaths.MissingNote([source]));
    }

    [Fact]
    public void Several_missing_are_counted_rather_than_named()
    {
        Source One() => new() { Id = Ids.NewSource(), Path = "a.mkv" };

        Assert.Equal("Choose a folder to search for 3 missing files", MediaPaths.SearchTitle([One(), One(), One()]));
        Assert.Equal("2 media files are missing. Control Alt M looks for them", MediaPaths.MissingNote([One(), One()]));
        Assert.Equal(string.Empty, MediaPaths.MissingNote([]));
    }

    [Fact]
    public void Review_finds_media_stored_relative_to_the_project()
    {
        var project = InFolder("project");
        var source = Linked(project, Touch("project", "take.mkv"));
        source.Duration = 10;
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = source.Id, SourceIn = 0, SourceOut = 10 });

        Assert.DoesNotContain(ProjectReview.Issues(project), i => i.Kind == IssueKind.MissingMedia);
    }
}
