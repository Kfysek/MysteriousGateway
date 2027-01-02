using System.Diagnostics.Tracing;
namespace MysteriousGateway;

// Elapsed times only. Event payloads can contain URLs or machine details.
sealed class StartupTrace : EventListener
{
    readonly long origin=Environment.TickCount64;
    protected override void OnEventSourceCreated(EventSource source){
        if(source.Name is "System.Net.NameResolution" or "System.Net.Sockets" or "System.Net.Security" or "System.Net.Http")
            EnableEvents(source,EventLevel.Informational);
    }
    protected override void OnEventWritten(EventWrittenEventArgs e){
        if(e.EventName is "ResolutionStart" or "ResolutionStop" or "ConnectStart" or "ConnectStop" or "HandshakeStart" or "HandshakeStop" or "RequestHeadersStart" or "ResponseHeadersStop" or "RequestFailed")
            GatewayLog.Write($"START HTTP +{Environment.TickCount64-origin}ms {e.EventName} {e.ActivityId}");
    }
}
