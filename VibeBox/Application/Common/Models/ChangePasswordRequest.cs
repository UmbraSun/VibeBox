namespace Application.Common.Models;

public sealed record ChangePasswordRequest(
    string CurrentPassword,
    string NewPassword);
