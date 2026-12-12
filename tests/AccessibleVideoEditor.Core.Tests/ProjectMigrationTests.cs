using System.Text.Json.Nodes;
using AccessibleVideoEditor.Core.Model;
using AccessibleVideoEditor.Core.Serialization;

namespace AccessibleVideoEditor.Core.Tests;

/// <summary>
/// The migration chain, exercised with invented versions so it is proven
/// before the real second version needs it.
/// </summary>
public class ProjectMigrationTests
{
    private sealed class Step(int from, Action<JsonObject> migrate) : IProjectMigration
    {
        public int From => from;

        public void Migrate(JsonObject root) => migrate(root);
    }

    private static JsonObject Doc(int? version) =>
        version is { } v
            ? new JsonObject { ["schemaVersion"] = v, ["name"] = "x" }
            : new JsonObject { ["name"] = "x" };

    [Fact]
    public void Steps_run_in_order_from_the_files_version_to_the_current_one()
    {
        var trail = new List<int>();
        var chain = new ProjectMigrations(4,
        [
            new Step(3, _ => trail.Add(3)),
            new Step(1, _ => trail.Add(1)),
            new Step(2, _ => trail.Add(2)),
        ]);

        var root = Doc(2);
        var started = chain.Upgrade(root);

        Assert.Equal(2, started);
        Assert.Equal([2, 3], trail);
        Assert.Equal(4, (int)root["schemaVersion"]!);
    }

    [Fact]
    public void A_step_can_reshape_the_tree()
    {
        var chain = new ProjectMigrations(2,
        [
            new Step(1, root =>
            {
                root["name"] = "renamed " + (string)root["name"]!;
            }),
        ]);

        var root = Doc(1);
        chain.Upgrade(root);

        Assert.Equal("renamed x", (string)root["name"]!);
    }

    [Fact]
    public void A_current_file_is_left_alone()
    {
        var ran = false;
        var chain = new ProjectMigrations(2, [new Step(1, _ => ran = true)]);

        var root = Doc(2);
        chain.Upgrade(root);

        Assert.False(ran);
        Assert.Equal(2, (int)root["schemaVersion"]!);
    }

    [Fact]
    public void A_file_with_no_version_is_the_first_format()
    {
        var ran = false;
        var chain = new ProjectMigrations(2, [new Step(1, _ => ran = true)]);

        var root = Doc(null);
        var started = chain.Upgrade(root);

        Assert.Equal(1, started);
        Assert.True(ran);
        Assert.Equal(2, (int)root["schemaVersion"]!);
    }

    [Fact]
    public void A_newer_file_is_refused_with_a_message_that_says_what_to_do()
    {
        var chain = new ProjectMigrations(2, [new Step(1, _ => { })]);

        var error = Assert.Throws<InvalidDataException>(() => chain.Upgrade(Doc(3)));

        Assert.Contains("version 3", error.Message);
        Assert.Contains("up to 2", error.Message);
        Assert.Contains("newer version", error.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void A_version_that_never_existed_is_refused(int version)
    {
        var chain = new ProjectMigrations(2, [new Step(1, _ => { })]);

        Assert.Throws<InvalidDataException>(() => chain.Upgrade(Doc(version)));
    }

    [Fact]
    public void A_version_that_is_not_a_number_is_refused()
    {
        var root = new JsonObject { ["schemaVersion"] = "two" };

        Assert.Throws<InvalidDataException>(() => ProjectMigrations.Default.Upgrade(root));
    }

    [Fact]
    public void A_gap_in_the_chain_is_caught_when_it_is_built()
    {
        Assert.Throws<ArgumentException>(() => new ProjectMigrations(3, [new Step(2, _ => { })]));
    }

    [Fact]
    public void A_duplicate_or_out_of_range_step_is_caught_when_it_is_built()
    {
        Assert.Throws<ArgumentException>(() =>
            new ProjectMigrations(2, [new Step(1, _ => { }), new Step(1, _ => { })]));
        Assert.Throws<ArgumentException>(() => new ProjectMigrations(2, [new Step(2, _ => { })]));
        Assert.Throws<ArgumentException>(() => new ProjectMigrations(2, [new Step(0, _ => { })]));
    }

    [Fact]
    public void Deserialise_applies_the_chain_before_reading_the_model()
    {
        // A "version 0" field name that the real model would not understand:
        // only a migration that ran first could make this load.
        var chain = new ProjectMigrations(2,
        [
            new Step(1, root =>
            {
                root["name"] = root["title"]!.DeepClone();
                root.Remove("title");
            }),
        ]);

        var project = ProjectJson.Deserialise(
            """{ "schemaVersion": 1, "title": "from the old shape" }""", chain);

        Assert.Equal("from the old shape", project.Name);
    }

    [Fact]
    public void The_real_chain_covers_every_version_up_to_the_current_one()
    {
        Assert.Equal(Project.CurrentSchemaVersion, ProjectMigrations.Default.CurrentVersion);
    }

    [Fact]
    public void A_project_from_a_newer_build_is_refused_by_the_loader()
    {
        var json = $$"""{ "schemaVersion": {{Project.CurrentSchemaVersion + 1}}, "name": "future" }""";

        var error = Assert.Throws<InvalidDataException>(() => ProjectJson.Deserialise(json));

        Assert.Contains("newer version", error.Message);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    public void A_document_that_is_not_an_object_is_refused(string json)
    {
        Assert.Throws<InvalidDataException>(() => ProjectJson.Deserialise(json));
    }

    [Fact]
    public void A_file_with_no_version_still_loads_as_the_current_format()
    {
        var project = ProjectJson.Deserialise("""{ "name": "old" }""");

        Assert.Equal("old", project.Name);
        Assert.Equal(Project.CurrentSchemaVersion, project.SchemaVersion);
    }
}
