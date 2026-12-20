namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Authorization;
using Cirreum.Conductor;
using Cirreum.Diagnostics;
using Cirreum.Domain.Tests.AuthorizationPipeline;
using Microsoft.Extensions.DependencyInjection;
using System.Diagnostics.Metrics;

public class OperationTelemetryTests {

	/// <summary>Only this class dispatches it, so its measurements are not mixed with other tests'.</summary>
	public sealed record MeasuredCommand : IOperation<string>;

	public sealed class MeasuredCommandHandler : IOperationHandler<MeasuredCommand, string> {
		public Task<Result<string>> HandleAsync(MeasuredCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("measured"));
	}

	[Fact]
	public async Task Dispatch_RecordsMetrics_WithoutATraceListener() {
		var observed = new List<(string Instrument, KeyValuePair<string, object?>[] Tags)>();
		using var meterListener = new MeterListener {
			InstrumentPublished = (instrument, l) => {
				if (instrument.Meter.Name == CirreumTelemetry.Meters.ConductorDispatcher) {
					l.EnableMeasurementEvents(instrument);
				}
			}
		};
		meterListener.SetMeasurementEventCallback<long>((instrument, _, tags, _) => Capture(instrument, tags));
		meterListener.SetMeasurementEventCallback<double>((instrument, _, tags, _) => Capture(instrument, tags));
		meterListener.Start();

		var user = TestUserState.CreateAuthenticated(
			"admin-telemetry", "Admin User", [ApplicationRoles.AppAdminRole]);
		using var provider = AuthorizationTestHost.Build(user);
		var dispatcher = provider.GetRequiredService<IDispatcher>();

		var result = await dispatcher.DispatchAsync(new MeasuredCommand());

		result.IsSuccess.Should().BeTrue();

		// The meter is process-wide, so tests running in parallel keep adding to the list.
		(string Instrument, KeyValuePair<string, object?>[] Tags)[] snapshot;
		lock (observed) {
			snapshot = [.. observed];
		}

		snapshot.Select(o => o.Instrument).Should().Contain([
			ConductorTelemetry.OperationsTotalMetric,
			ConductorTelemetry.OperationsDurationHistogram]);
		snapshot.Should().AllSatisfy(o => {
			o.Instrument.Should().StartWith("cirreum.conductor.");
			o.Tags.Select(t => t.Key).Should().NotContain([
				"operation.succeeded",
				ConductorTelemetry.OperationFailedTag,
				ConductorTelemetry.OperationCanceledTag]);
			o.Tags.Should().Contain(t => t.Key == ConductorTelemetry.OperationStatusTag && Equals(t.Value, "success"));
		});

		void Capture(Instrument instrument, ReadOnlySpan<KeyValuePair<string, object?>> tags) {
			var copy = tags.ToArray();
			if (copy.Any(t => t.Key == ConductorTelemetry.OperationTypeTag && Equals(t.Value, nameof(MeasuredCommand)))) {
				lock (observed) {
					observed.Add((instrument.Name, copy));
				}
			}
		}
	}

}
