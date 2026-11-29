namespace LinQL.StrawberryShake.Tests;

using FluentAssertions;
using global::StrawberryShake;
using Xunit;

public class EntityStoreWriterTests
{
    [Fact]
    public void WritingTheSameEntityTwiceRecordsOneId()
    {
        // A response can reach one entity along more than one path. The data info publishes what changed, so
        // recording the id per write would announce one entity as several updates.
        var store = new EntityStore();
        var writer = new EntityStoreWriter();
        var film = new TestFilm("A New Hope", 4);

        store.Update(session =>
        {
            writer.Bind(session);
            writer.Write("Film", "1", film);
            writer.Write("Film", "1", film);
        });

        writer.Ids.Should().ContainSingle().Which.Should().Be(new EntityId("Film", "1"));
    }
}
