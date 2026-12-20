namespace Cirreum.Domain.Tests.RemoteServices;

using Cirreum.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;

/// <summary>
/// A request that runs into <see cref="HttpClient.Timeout"/> fails like any other network failure. Only a
/// cancellation that the caller asked for is thrown.
/// </summary>
public class RemoteClientTimeoutTests {

	private sealed record OrderDto(int Id);

	/// <summary>Never answers; gives up only when the request is canceled.</summary>
	private sealed class SilentHandler : HttpMessageHandler {

		public int Calls { get; private set; }

		protected override async Task<HttpResponseMessage> SendAsync(
			HttpRequestMessage request,
			CancellationToken cancellationToken) {
			this.Calls++;
			await Task.Delay(Timeout.Infinite, cancellationToken);
			return new HttpResponseMessage(HttpStatusCode.OK);
		}

	}

	/// <summary>Gives up by itself, without a timeout and without the caller asking for it.</summary>
	private sealed class CancelingHandler : HttpMessageHandler {
		protected override Task<HttpResponseMessage> SendAsync(
			HttpRequestMessage request,
			CancellationToken cancellationToken) => throw new OperationCanceledException("handler gave up");
	}

	private static TestRemoteClient Create(HttpMessageHandler handler, TimeSpan? timeout = null) =>
		new(new HttpClient(handler) {
			BaseAddress = new Uri("https://remote.test/"),
			Timeout = timeout ?? TimeSpan.FromMilliseconds(50)
		});

	[Fact]
	public async Task Timeout_is_returned_as_a_failed_result() {
		var result = await Create(new SilentHandler()).Get("api/orders");

		result.IsFailure.Should().BeTrue();
		var error = result.Error.Should().BeOfType<TimeoutException>().Subject;
		error.Message.Should().Contain("GET").And.Contain("in time");
		error.InnerException.Should().BeAssignableTo<OperationCanceledException>("the original is kept for logs");
	}

	[Fact]
	public async Task Timeout_is_returned_when_a_value_is_expected() {
		var result = await Create(new SilentHandler()).GetJson<OrderDto>("api/orders/1");

		result.IsFailure.Should().BeTrue();
		result.Error.Should().BeOfType<TimeoutException>();
	}

	[Fact]
	public async Task Caller_that_cancels_gets_the_cancellation() {
		using var source = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

		var act = () => Create(new SilentHandler(), TimeSpan.FromSeconds(30)).Get("api/orders", source.Token);

		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Timeout_with_a_token_that_was_not_canceled_is_returned() {
		using var source = new CancellationTokenSource();

		var result = await Create(new SilentHandler()).Get("api/orders", source.Token);

		result.Error.Should().BeOfType<TimeoutException>();
	}

	[Fact]
	public async Task Cancellation_that_is_not_a_timeout_is_still_thrown() {
		var act = () => Create(new CancelingHandler(), TimeSpan.FromSeconds(30)).Get("api/orders");

		await act.Should().ThrowAsync<OperationCanceledException>();
	}

	[Fact]
	public async Task Raw_request_still_throws_what_HttpClient_throws() {
		var act = () => Create(new SilentHandler()).GetRaw("api/orders");

		(await act.Should().ThrowAsync<TaskCanceledException>())
			.Which.InnerException.Should().BeOfType<TimeoutException>();
	}

	[Fact]
	public async Task Retry_tries_again_after_a_timeout() {
		var handler = new SilentHandler();
		var client = Create(handler);

		var result = await client.Retry(ct => client.Get("api/orders", ct), maxAttempts: 2);

		result.Error.Should().BeOfType<TimeoutException>();
		handler.Calls.Should().Be(2);
	}

	[Fact]
	public async Task Timeout_is_measured_as_a_failure() {
		var tags = new List<KeyValuePair<string, object?>[]>();
		using var listener = new MeterListener {
			InstrumentPublished = (instrument, l) => {
				if (instrument.Meter.Name == CirreumTelemetry.Meters.RemoteServicesClient) {
					l.EnableMeasurementEvents(instrument);
				}
			}
		};
		listener.SetMeasurementEventCallback<long>((_, _, measured, _) => {
			// HEAD marks this test's measurements: the meter is shared with tests that run in parallel.
			if (measured.ToArray().Contains(new("http.request.method", "HEAD"))) {
				lock (tags) {
					tags.Add(measured.ToArray());
				}
			}
		});
		listener.Start();

		await Create(new SilentHandler()).Exists("api/orders");

		KeyValuePair<string, object?>[][] snapshot;
		lock (tags) {
			snapshot = [.. tags];
		}
		snapshot.Should().NotBeEmpty().And.AllSatisfy(measured => measured.Should()
			.Contain(new KeyValuePair<string, object?>("remote_services.request.status", "failure"))
			.And.Contain(new KeyValuePair<string, object?>("error.type", typeof(TimeoutException).FullName)));
	}

}
