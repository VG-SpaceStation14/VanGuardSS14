#nullable enable
using System.Linq;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Players.PlayTimeTracking;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Preferences;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.IoC;
using Robust.Shared.Log;

namespace Content.IntegrationTests.Tests._VanGuard.Quirks;

/// <summary>
///     Regression test for the VanGuard antagonist tab: the fixed six-column row
///     layout was replaced with a wrapping card grid, but all cards still have to
///     be built from the existing antagonist prototype data.
/// </summary>
[TestFixture]
public sealed class AntagTabUiTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task AntagGridIsResponsiveAndRebuilds()
    {
        HumanoidProfileEditor? editor = null;

        await Client.WaitAssertion(() =>
        {
            editor = new HumanoidProfileEditor(
                Client.Resolve<IClientPreferencesManager>(),
                Client.Resolve<IConfigurationManager>(),
                CEntMan,
                Client.Resolve<IFileDialogManager>(),
                Client.Resolve<ILogManager>(),
                Client.Resolve<IPlayerManager>(),
                CProtoMan,
                Client.Resolve<IResourceManager>(),
                Client.Resolve<JobRequirementsManager>(),
                Client.Resolve<MarkingManager>());

            editor.SetProfile(HumanoidCharacterProfile.DefaultWithSpecies("Human", Sex.Male), 0);
        });

        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var grid = editor!.FindControl<WrapContainer>("AntagGrid");
            Assert.That(grid, Is.Not.Null, "the antagonist tab has no wrapping grid");
            Assert.That(grid!.LayoutAxis, Is.EqualTo(Axis.Horizontal));

            var cards = grid.Children.OfType<ContainerButton>().ToList();
            Assert.That(cards, Is.Not.Empty, "no antagonist cards were built");
            Assert.That(grid.Children.All(child => child is ContainerButton), Is.True,
                "antagonist cards must not be grouped into fixed-width row BoxContainers");

            // The whole square is the button, and the name lives inside that square.
            Assert.That(cards.All(card => card.Disabled || card.Children
                    .OfType<BoxContainer>()
                    .Single()
                    .Children
                    .OfType<Label>()
                    .Any(label => !string.IsNullOrWhiteSpace(label.Text))),
                Is.True,
                "an available antagonist card has no visible name inside it");

            editor!.RefreshAntags();
            Assert.That(grid.Children.OfType<ContainerButton>().Count(), Is.EqualTo(cards.Count),
                "rebuilding the antagonist tab changed the number of cards");
        });

        await Client.WaitAssertion(() => editor!.Dispose());
    }
}
