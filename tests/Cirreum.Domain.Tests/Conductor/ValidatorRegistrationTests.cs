namespace Cirreum.Domain.Tests.Conductor;

using Cirreum.Conductor;
using Cirreum.Domain.Tests.AuthorizationPipeline;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.DependencyInjection;

/// <summary>
/// A class that validates several operations is registered for each of them.
/// </summary>
public class ValidatorRegistrationTests {

	public sealed record RenameCommand(string Name) : IOperation<string>;

	public sealed record RelabelCommand(string Label) : IOperation<string>;

	public sealed class RenameCommandHandler : IOperationHandler<RenameCommand, string> {
		public Task<Result<string>> HandleAsync(RenameCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	public sealed class RelabelCommandHandler : IOperationHandler<RelabelCommand, string> {
		public Task<Result<string>> HandleAsync(RelabelCommand operation, CancellationToken cancellationToken)
			=> Task.FromResult(Result<string>.Success("ran"));
	}

	public sealed class NamingValidator : AbstractValidator<RenameCommand>, IValidator<RelabelCommand> {

		private readonly InlineValidator<RelabelCommand> _relabel = new();

		public NamingValidator() {
			this.RuleFor(command => command.Name).NotEmpty();
			this._relabel.RuleFor(command => command.Label).NotEmpty();
		}

		public ValidationResult Validate(RelabelCommand instance) => this._relabel.Validate(instance);

		public Task<ValidationResult> ValidateAsync(RelabelCommand instance, CancellationToken cancellation = default)
			=> this._relabel.ValidateAsync(instance, cancellation);

		Task<ValidationResult> IValidator.ValidateAsync(IValidationContext context, CancellationToken cancellation)
			=> context.InstanceToValidate is RelabelCommand
				? ((IValidator)this._relabel).ValidateAsync(context, cancellation)
				: base.ValidateAsync(ValidationContext<RenameCommand>.GetFromNonGenericContext(context), cancellation);

	}

	private static async Task<Result<string>> DispatchAsync(IOperation<string> operation) {
		using var provider = AuthorizationTestHost.Build(TestUserState.CreateAuthenticated("user-1", "User", []));
		using var scope = provider.CreateScope();
		return await scope.ServiceProvider.GetRequiredService<IDispatcher>().DispatchAsync(operation);
	}

	[Fact]
	public async Task Each_operation_is_validated() {
		(await DispatchAsync(new RenameCommand(""))).IsFailure.Should().BeTrue();
		(await DispatchAsync(new RelabelCommand(""))).IsFailure.Should().BeTrue();
	}

	[Fact]
	public async Task Valid_operations_run() {
		(await DispatchAsync(new RenameCommand("name"))).IsSuccess.Should().BeTrue();
		(await DispatchAsync(new RelabelCommand("label"))).IsSuccess.Should().BeTrue();
	}

}
