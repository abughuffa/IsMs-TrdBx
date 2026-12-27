namespace CleanArchitecture.Blazor.Application.TrdBx.Features.MyData.Local.RestoreBackup.Commands.Create;

/// <summary>Creates a backup. Succeeds only when the backup file was written; the data is its file name.</summary>
public record CreateBackupCommand(string BackupName) : IRequest<Result<string>>;

public class CreateBackupCommandValidator : AbstractValidator<CreateBackupCommand>
{
    public CreateBackupCommandValidator()
    {
        RuleFor(v => v.BackupName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage(_ => AppText.Get("Enter a backup name."))
            .MaximumLength(BackupNames.MaxLength)
            .Matches(BackupNames.Pattern)
            .WithMessage(_ => AppText.Get("Use only letters, digits, '-' and '_' in the backup name, and start it with a letter or digit."))
            .Must(name => !BackupNames.IsAutomatic(name))
            .WithMessage(_ => AppText.Get("Names starting with '{0}-' or '{1}-' are kept for automatic backups.", BackupNames.DailyPrefix, BackupNames.SafetyPrefix));
    }
}

public class CreateBackupCommandHandler : IRequestHandler<CreateBackupCommand, Result<string>>
{
    private readonly IBackupRestoreService _service;
    private readonly IPermissionService _permissionService;

    public CreateBackupCommandHandler(IBackupRestoreService service, IPermissionService permissionService)
    {
        _service = service;
        _permissionService = permissionService;
    }

    public async ValueTask<Result<string>> Handle(CreateBackupCommand request, CancellationToken cancellationToken)
    {
        if (!await _permissionService.HasPermissionAsync(Permissions.RestoreBackup.Backup))
            return await Result<string>.FailureAsync(AppText.Get("You do not have permission to create backups."));

        try
        {
            var fileName = await _service.CreateBackupAsync(request.BackupName);
            return await Result<string>.SuccessAsync(fileName);
        }
        catch (Exception ex)
        {
            return await Result<string>.FailureAsync(ex.Message);
        }
    }
}
