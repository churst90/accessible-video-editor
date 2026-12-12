using AccessibleVideoEditor.Core.Model;

namespace AccessibleVideoEditor.Core.Tests;

public class PlacementTests
{
    [Fact]
    public void Numpad_layout_matches_the_keypad()
    {
        Assert.Equal((0, 0), (new Placement(7).Column, new Placement(7).Row));
        Assert.Equal((1, 1), (new Placement(5).Column, new Placement(5).Row));
        Assert.Equal((2, 2), (new Placement(3).Column, new Placement(3).Row));
    }

    [Fact]
    public void Centre_cell_resolves_to_the_centre_of_the_canvas()
    {
        var (x, y) = new Placement(5).Resolve();

        Assert.Equal(0.5, x, 3);
        Assert.Equal(0.5, y, 3);
    }

    [Theory]
    [InlineData(7, HorizontalAnchor.Left, VerticalAnchor.Top)]
    [InlineData(5, HorizontalAnchor.Centre, VerticalAnchor.Middle)]
    [InlineData(3, HorizontalAnchor.Right, VerticalAnchor.Bottom)]
    public void Anchor_is_derived_from_the_cell(int cell, HorizontalAnchor horizontal, VerticalAnchor vertical)
    {
        // Corner placements must grow inward, or they drift off-canvas the
        // moment the text length changes.
        var anchor = new Placement(cell).Anchor;

        Assert.Equal(horizontal, anchor.Horizontal);
        Assert.Equal(vertical, anchor.Vertical);
    }

    [Fact]
    public void Sub_cells_give_eighty_one_distinct_positions()
    {
        var positions = new HashSet<(double, double)>();

        for (var cell = 1; cell <= 9; cell++)
        {
            for (var sub = 1; sub <= 9; sub++)
            {
                positions.Add(new Placement(cell, sub).Resolve());
            }
        }

        Assert.Equal(81, positions.Count);
    }

    [Fact]
    public void Nudging_cannot_push_a_graphic_off_canvas()
    {
        var placement = new Placement(9).Nudge(5, 5);
        var (x, y) = placement.Resolve();

        Assert.InRange(x, 0, 1);
        Assert.InRange(y, 0, 1);
    }

    [Theory]
    [InlineData(7, "top left - x 17%, y 17%")]
    [InlineData(8, "top centre - x 50%, y 17%")]
    [InlineData(9, "top right - x 83%, y 17%")]
    [InlineData(4, "left - x 17%, y 50%")]
    [InlineData(5, "centre - x 50%, y 50%")]
    [InlineData(6, "right - x 83%, y 50%")]
    [InlineData(1, "bottom left - x 17%, y 83%")]
    [InlineData(2, "bottom centre - x 50%, y 83%")]
    [InlineData(3, "bottom right - x 83%, y 83%")]
    public void Every_cell_is_named_and_gives_its_percentages(int cell, string expected)
    {
        Assert.Equal(expected, new Placement(cell).Describe());
    }

    [Fact]
    public void A_sub_cell_and_a_nudge_are_both_spoken()
    {
        Assert.Equal("centre, sub-cell 1 - x 39%, y 61%", new Placement(5, 1).Describe());
        Assert.Equal("centre, sub-cell 9 - x 61%, y 39%", new Placement(5, 9).Describe());
        Assert.Equal("centre, nudged - x 60%, y 40%", new Placement(5).Nudge(0.1, -0.1).Describe());
    }

    [Fact]
    public void A_sub_cell_outside_one_to_nine_is_the_cell_centre()
    {
        Assert.Equal("centre - x 50%, y 50%", new Placement(5, 10).Describe());
        Assert.Equal("centre - x 50%, y 50%", new Placement(5, -1).Describe());
    }

    [Fact]
    public void Nudges_accumulate_and_are_clamped_so_nothing_leaves_the_canvas()
    {
        var placement = new Placement(5).Nudge(0.4, 0).Nudge(0.4, 0);
        Assert.Equal(0.8, placement.NudgeX, 6);

        var far = new Placement(5).Nudge(5, -5);
        Assert.Equal(1, far.NudgeX);
        Assert.Equal(-1, far.NudgeY);

        var (x, y) = far.Resolve();
        Assert.Equal(1, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void The_named_placements_are_centre_and_lower_third()
    {
        Assert.Equal(5, Placement.Centre.Cell);
        Assert.Equal(2, Placement.LowerThird.Cell);
    }
}
