namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.Commands.Delete;

public record DeleteBackupCommand(string BackupName) : IRequest<Result>;

public class DeleteBackupCommandValidator : AbstractValidator<DeleteBackupCommand>
{
    public DeleteBackupCommandValidator()
    {
        RuleFor(v => v.BackupName).NotEmpty().WithMessage(_ => AppText.Get("Choose a backup to delete."));
    }
}

public class DeleteBackupCommandHandler : IRequestHandler<DeleteBackupCommand, Result>
{
    private readonly IBackupRestoreService _service;
    private readonly IPermissionService _permissionService;

    public DeleteBackupCommandHandler(IBackupRestoreService service, IPermissionService permissionService)
    {
        _service = service;
        _permissionService = permissionService;
    }

    public async ValueTask<Result> Handle(DeleteBackupCommand request, CancellationToken cancellationToken)
    {
        if (!await _permissionService.HasPermissionAsync(Permissions.RestoreBackup.Delete))
            return await Result.FailureAsync(AppText.Get("You do not have permission to delete backups."));

        try
        {
            await _service.DeleteBackupAsync(request.BackupName);
            return await Result.SuccessAsync();
        }
        catch (Exception ex)
        {
            return await Result.FailureAsync(ex.Message);
        }
    }
}
