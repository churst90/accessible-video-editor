using AccessibleVideoEditor.Core.Editing;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Timeline;
using AccessibleVideoEditor.Engine;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// Colour correction said in words, measured rather than judged by eye, and
/// rendered. The advice numbers come from running the filters on real frames.
/// </summary>
public class ColourCorrectionTests
{
    private static Project TwoSegments()
    {
        var project = Project.CreateDefault("colour");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var take = new Source { Id = Ids.NewSource(), Path = "/media/take.mkv", Kind = SourceKind.Video, Duration = 60 };
        project.Sources.Add(take);
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 0, SourceOut = 5, Text = "one" });
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 10, SourceOut = 15, Text = "two" });
        return project;
    }

    [Theory]
    [InlineData(0, 0, 100, 100, "no colour correction")]
    [InlineData(1, 0, 100, 100, "exposure up 1 stop")]
    [InlineData(-0.5, 0, 100, 100, "exposure down 0.5 stops")]
    [InlineData(1.25, -20, 110, 90, "exposure up 1.25 stops, cooler 20 percent, saturation 110 percent, contrast 90 percent")]
    [InlineData(0, 35, 100, 100, "warmer 35 percent")]
    [InlineData(0, 0, 0, 100, "saturation 0 percent")]
    public void Said_in_words_and_read_back_the_same(double exposure, double warmth, double saturation, double contrast, string said)
    {
        var colour = new ColourCorrection { Exposure = exposure, Warmth = warmth, Saturation = saturation, Contrast = contrast };

        Assert.Equal(said, colour.Describe());
        Assert.Equal(colour, ColourCorrection.Parse(said));
    }

    [Theory]
    [InlineData("exposure 1", 1, 0, 100)]
    [InlineData("exposure -1.5", -1.5, 0, 100)]
    [InlineData("brighter 0.5 and cooler 10", 0.5, -10, 100)]
    [InlineData("darker 1", -1, 0, 100)]
    [InlineData("Warmth -30%, saturation 120%", 0, -30, 120)]
    [InlineData("exposure down by 2 stops", -2, 0, 100)]
    [InlineData("reset", 0, 0, 100)]
    public void Reads_what_a_person_would_type(string text, double exposure, double warmth, double saturation)
    {
        var colour = ColourCorrection.Parse(text);

        Assert.NotNull(colour);
        Assert.Equal(exposure, colour.Exposure);
        Assert.Equal(warmth, colour.Warmth);
        Assert.Equal(saturation, colour.Saturation);
    }

    [Theory]
    [InlineData("")]
    [InlineData("brighter")]
    [InlineData("exposure 4")]
    [InlineData("warmer 150")]
    [InlineData("saturation 250")]
    [InlineData("contrast 20")]
    [InlineData("exposure 1, sharper 10")]
    [InlineData("make it nicer")]
    public void Refuses_what_it_cannot_read_or_cannot_do(string text) =>
        Assert.Null(ColourCorrection.Parse(text));

    [Fact]
    public void Filters_run_exposure_then_warmth_then_saturation_and_contrast()
    {
        var colour = new ColourCorrection { Exposure = 1, Warmth = 20, Saturation = 120, Contrast = 90 };

        Assert.Equal(
            "exposure=exposure=1,colortemperature=temperature=5900:pl=1,eq=contrast=0.9:saturation=1.2",
            ColourFilters.Build(colour));
    }

    [Fact]
    public void Cooler_is_a_higher_colour_temperature_and_neutral_is_nothing()
    {
        Assert.Equal("colortemperature=temperature=8000:pl=1", ColourFilters.Build(new ColourCorrection { Warmth = -50 }));
        Assert.Null(ColourFilters.Build(ColourCorrection.None));
        Assert.Null(ColourFilters.Build(null));
    }

    private static QualityReport Measured(double? brightness, double? warmth = 0, double? saturation = 40) =>
        new("take1.mkv", brightness, warmth, saturation, null, null, []);

    [Theory]
    [InlineData(71, 1)] // measured: one stop on a frame at 71 gives 126
    [InlineData(60, 1.25)]
    [InlineData(40, 2)] // clamped
    [InlineData(200, -0.75)]
    [InlineData(110, 0)] // a little dark is left alone
    [InlineData(10, 0)] // black has nothing to raise
    public void Exposure_advice_aims_for_mid_grey(double brightness, double stops) =>
        Assert.Equal(stops, ColourFilters.Suggest(Measured(brightness)).Exposure);

    [Theory]
    [InlineData(30, -100)]
    [InlineData(18, -60)]
    [InlineData(-15, 50)]
    [InlineData(12, 0)] // within what the analyser calls neutral
    public void A_colour_cast_is_corrected_the_other_way(double cast, double warmth) =>
        Assert.Equal(warmth, ColourFilters.Suggest(Measured(125, cast)).Warmth);

    [Fact]
    public void Heavy_saturation_is_eased_and_a_pale_picture_is_left_alone()
    {
        Assert.Equal(85, ColourFilters.Suggest(Measured(125, 0, 130)).Saturation);
        Assert.Equal(100, ColourFilters.Suggest(Measured(125, 0, 5)).Saturation);
    }

    [Fact]
    public void Advice_says_what_is_wrong_and_what_to_do()
    {
        var report = Measured(60, 18);
        var adjustment = ColourFilters.Suggest(report);

        Assert.Equal(
            "take1.mkv is dark and warm. Suggest exposure up 1.25 stops, cooler 60 percent",
            ColourFilters.Advise(report, adjustment, ColourFilters.Combine(null, adjustment)));
        Assert.Equal("take1.mkv looks right, nothing to correct",
            ColourFilters.Advise(Measured(125), ColourCorrection.None, ColourCorrection.None));
        Assert.Equal("take1.mkv has no picture to measure",
            ColourFilters.Advise(Measured(null), ColourCorrection.None, ColourCorrection.None));
    }

    [Fact]
    public void Asking_again_refines_what_is_already_there()
    {
        // Measured through exposure up 1, the picture is still a little dark
        // and warm, so the advice is the whole correction it would leave.
        var current = new ColourCorrection { Exposure = 1, Contrast = 110 };
        var report = Measured(92, 15);
        var adjustment = ColourFilters.Suggest(report);
        var result = ColourFilters.Combine(current, adjustment);

        Assert.Equal(new ColourCorrection { Exposure = 1.5, Warmth = -50, Contrast = 110 }, result);
        Assert.Equal(
            "take1.mkv is dark and warm. Suggest exposure up 1.5 stops, cooler 50 percent, contrast 110 percent",
            ColourFilters.Advise(report, adjustment, result));
    }

    [Fact]
    public void At_the_limit_it_says_so_instead_of_offering_the_same_again()
    {
        // Measured on a dark tinted clip: after exposure up 1 and cooler 100
        // the cast still reads 16, and there is no further to go.
        var current = new ColourCorrection { Exposure = 1, Warmth = -100 };
        var report = Measured(125, 16);
        var adjustment = ColourFilters.Suggest(report);

        Assert.Equal(
            "take1.mkv is still warm, and exposure up 1 stop, cooler 100 percent is as far as it goes",
            ColourFilters.Advise(report, adjustment, ColourFilters.Combine(current, adjustment), current));
    }

    [Fact]
    public void Combining_stays_within_the_limits()
    {
        var result = ColourFilters.Combine(
            new ColourCorrection { Exposure = 2.5, Warmth = -80, Saturation = 120 },
            new ColourCorrection { Exposure = 2, Warmth = -60, Saturation = 85 });

        Assert.Equal(3, result.Exposure);
        Assert.Equal(-100, result.Warmth);
        Assert.Equal(102, result.Saturation);
    }

    [Fact]
    public void Setting_colour_corrects_only_the_segment_under_the_cursor()
    {
        var project = TwoSegments();

        var result = EditOperations.SetColour(project, 1, new ColourCorrection { Exposure = 0.5 });

        Assert.Equal("colour, exposure up 0.5 stops", result.Announce());
        Assert.Equal(0.5, project.Spine[0].Colour!.Exposure);
        Assert.Null(project.Spine[1].Colour);
    }

    [Fact]
    public void Setting_the_same_again_or_neutral_on_neutral_changes_nothing()
    {
        var project = TwoSegments();
        EditOperations.SetColour(project, 1, new ColourCorrection { Warmth = 10 });

        var again = EditOperations.SetColour(project, 1, new ColourCorrection { Warmth = 10 });
        Assert.False(again.Changed);
        Assert.Equal("already warmer 10 percent", again.Announce());

        Assert.False(EditOperations.SetColour(project, 7, ColourCorrection.None).Changed);
    }

    [Fact]
    public void Resetting_removes_the_correction_rather_than_storing_a_neutral_one()
    {
        var project = TwoSegments();
        EditOperations.SetColour(project, 1, new ColourCorrection { Exposure = 1 });

        var result = EditOperations.SetColour(project, 1, ColourCorrection.None);

        Assert.Equal("colour correction removed", result.Announce());
        Assert.Null(project.Spine[0].Colour);
    }

    [Fact]
    public void A_card_or_hole_is_refused()
    {
        var project = Project.CreateDefault("card");
        project.Spine.Add(new HoleElement { Id = Ids.NewElement(), Length = 3 });

        var result = EditOperations.SetColour(project, 1, new ColourCorrection { Exposure = 1 });

        Assert.False(result.Changed);
        Assert.Equal("no footage under the cursor to correct", result.Announce());
    }

    [Fact]
    public void The_segment_render_applies_it_after_scaling()
    {
        var project = TwoSegments();
        project.Spine[0].Colour = new ColourCorrection { Saturation = 50 };
        var placed = TimelineMap.Build(project).Elements[0];

        var chain = SegmentFilters.VideoChain(project.Spine[0], placed, 1920, 1080, 30);

        Assert.Contains("fps=30,eq=contrast=1:saturation=0.5", chain);
    }
}

/// <summary>
/// The segment cache. It used to list the fields that matter by hand and left
/// out fades, speed and effects, so a changed fade rendered the old one.
/// </summary>
public class RenderCacheTests
{
    private static (Project Project, RenderCache Cache) Setup()
    {
        var project = Project.CreateDefault("cache");
        project.Settings.SpanPadIn = 0;
        project.Settings.SpanPadOut = 0;
        project.Settings.JumpCutDuration = 0;
        project.Settings.SceneTransitionDuration = 0;

        var take = new Source { Id = Ids.NewSource(), Path = "/media/take.mkv", Kind = SourceKind.Video, Duration = 60 };
        project.Sources.Add(take);
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 0, SourceOut = 5, Text = "one" });
        project.Spine.Add(new SpanElement { Id = Ids.NewElement(), Source = take.Id, SourceIn = 10, SourceOut = 15, Text = "two" });
        return (project, new RenderCache("/nowhere"));
    }

    private static string Key(Project project, RenderCache cache, int index) =>
        cache.KeyFor(project, TimelineMap.Build(project).Elements[index], RenderQuality.Draft);

    [Theory]
    [InlineData("fade")]
    [InlineData("speed")]
    [InlineData("colour")]
    [InlineData("hidden")]
    [InlineData("muted")]
    [InlineData("effect")]
    public void Anything_that_changes_the_segment_changes_its_key(string change)
    {
        var (project, cache) = Setup();
        var before = Key(project, cache, 0);
        var element = project.Spine[0];

        switch (change)
        {
            case "fade": element.FadeIn = 0.5; break;
            case "speed": element.Speed = 2; break;
            case "colour": element.Colour = new ColourCorrection { Exposure = 1 }; break;
            case "hidden": element.Hidden = true; break;
            case "muted": element.Muted = true; break;
            case "effect": element.Effects.Add(new AudioEffect { Kind = AudioEffectKind.HighPass }); break;
        }

        Assert.NotEqual(before, Key(project, cache, 0));
    }

    [Fact]
    public void Reordering_and_retyping_the_transcript_cost_nothing()
    {
        var (project, cache) = Setup();
        var first = Key(project, cache, 0);

        ((SpanElement)project.Spine[0]).Text = "something else entirely";
        (project.Spine[0], project.Spine[1]) = (project.Spine[1], project.Spine[0]);

        Assert.Equal(first, Key(project, cache, 1));
    }

    [Fact]
    public void Draft_and_master_are_cached_apart()
    {
        var (project, cache) = Setup();
        var placed = TimelineMap.Build(project).Elements[0];

        Assert.NotEqual(
            cache.KeyFor(project, placed, RenderQuality.Draft),
            cache.KeyFor(project, placed, RenderQuality.Master));
    }
}
