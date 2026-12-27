using AirPodsDesktop.Services;
using AirPodsDesktop.Studio;
using static Verify;

internal static class ControlIntentTests
{
    public static void Run(Action<string, Action> check)
    {
        check("cancelled device requests never enter the native worker", () =>
        {
            var service = new AirPodsControlService();
            try
            {
                service.StateAsync(new CancellationToken(true)).GetAwaiter().GetResult();
                throw new InvalidOperationException("Cancelled operation was accepted");
            }
            catch (OperationCanceledException) { }
            Equal("disconnected", service.StateAsync().GetAwaiter().GetResult().Phase);
        });
        check("shutdown closes admission before teardown and is idempotent", () =>
        {
            var service = new AirPodsControlService();
            service.Shutdown();
            service.Shutdown();
            try
            {
                service.StateAsync().GetAwaiter().GetResult();
                throw new InvalidOperationException("Closed service was reused");
            }
            catch (ObjectDisposedException) { }
        });
        check("commands need a current path and previously confirmed capabilities", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "同名耳机", null), 2,
                false, true, null, false, false, null, "", 41, 51);
            Equal(true, new ControlIntent(state, 0, 2).Allowed);
            Equal(false, new ControlIntent(state, 0, 4).Allowed);
            Equal(false, new ControlIntent(state with { OneEarAnc = null }, 2, 1).Allowed);
            Equal(false, new ControlIntent(state with { Revision = 0 }, 1, 1).Allowed);
            Equal(false, new ControlIntent(state with { Device = null }, 1, 1).Allowed);
            Equal(false, new ControlIntent(state, 1, 2).Allowed);
            Equal(false, new ControlIntent(state, 42, 0).Allowed);
        });
        check("same display name or reconnected path cannot confirm a previous action", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "同名耳机", null), 2,
                false, true, null, false, false, null, "", 41, 51);
            var action = new ControlIntent(state, 0, 3);
            var confirmed = state with { ListeningMode = 3, Revision = 52 };
            Equal(true, action.Confirmed(confirmed));
            Equal(false, action.Confirmed(state));
            Equal(false, action.Confirmed(confirmed with { ConnectionId = 42 }));
            Equal(false, action.Confirmed(confirmed with { Device = new("b", "同名耳机", null) }));
            Equal(false, action.Confirmed(confirmed with { Phase = "error" }));
        });
        check("invalid settings are rejected by the service without a command", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "同名耳机", null), 2,
                false, true, null, false, false, null, "", 41, 51);
            var service = new AirPodsControlService();
            var response = service.SetAsync(new(state, 0, 4), default).GetAwaiter().GetResult();
            Equal(false, response.Ok);
            Equal(true, response.Error?.Contains("尚未确认") == true);
        });
        check("only the targeted switch can confirm the change", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "同名耳机", null), 2,
                false, true, null, false, false, null, "", 41, 51);
            var conversation = new ControlIntent(state, 1, 1);
            Equal(false, conversation.Confirmed(state with { Speaking = true }));
            Equal(true, conversation.Confirmed(state with { ConversationAwareness = true }));
            Equal(false, new ControlIntent(state, 2, 0).Confirmed(state with { OneEarAnc = null }));
            Equal(true, new ControlIntent(state, 2, 0).Confirmed(state with { OneEarAnc = false }));
        });
        check("scene two must not reverse an intervening conversation or mode adjustment", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "同名耳机", null), 2,
                false, true, null, false, false, null, "", 41, 51);
            var talk = new ControlIntent(state, 0, 3);
            var after = state with { ListeningMode = 3, Revision = state.Revision + 1 };
            Equal(true, talk.CanContinueScene(after));
            Equal(false, talk.CanContinueScene(after with { ConnectionId = 55 }));
            Equal(false, talk.CanContinueScene(after with { ConversationAwareness = true }));
            Equal(false, talk.CanContinueScene(after with { ListeningMode = 2 }));
            Equal(false, new ControlIntent(state, 0, 1).CanContinueScene(after with { ListeningMode = 1 }));
        });
        check("only a unique initial endpoint can be preselected", () =>
        {
            var a = new ControlEndpoint("a", "AirPods Pro", null);
            var b = new ControlEndpoint("b", "AirPods Pro", null);
            Equal<ControlEndpoint?>(null, ControlChoice.Select([], null, null));
            Equal<ControlEndpoint?>(null, ControlChoice.Select([a,b], null, null));
            Equal(a, ControlChoice.Select([a], null, null));
            Equal(a, ControlChoice.Select([b,a], null, "a"));
            Equal(b, ControlChoice.Select([a,b], "b", "a"));
            Equal<ControlEndpoint?>(null, ControlChoice.Select([b], "a", null));
            Equal<ControlEndpoint?>(null, ControlChoice.Select([b], null, "a"));
        });
        check("scene highlights require a complete confirmed pair", () =>
        {
            var state = new ControlSnapshot("connected", new("a", "A", null), 2, false, false,
                false, false, false, null, "", 1, 2);
            Equal<int?>(2, ControlChoice.ActiveScene(state));
            Equal<int?>(null, ControlChoice.ActiveScene(state with { Phase = "error" }));
            Equal<int?>(null, ControlChoice.ActiveScene(state with { ConversationAwareness = null }));
            Equal<int?>(null, ControlChoice.ActiveScene(state with { ListeningMode = 3 }));
            Equal<int?>(3, ControlChoice.ActiveScene(state with { ListeningMode = 3, ConversationAwareness = true }));
        });
    }
}
