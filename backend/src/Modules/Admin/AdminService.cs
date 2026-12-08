using Admin.Contracts;
using Banks.Contracts;
using BuildingBlocks.Contracts;
using Classes.Contracts;
using Identity.Contracts;
using Notes.Contracts;
using Questions.Contracts;
using Resources.Contracts;

namespace Admin;

internal sealed class AdminService(
    IClassDirectory classes,
    IUserDirectory users,
    IBankDirectory banks,
    INoteDirectory notes,
    IResourceDirectory resources,
    IQuestionCatalog questions)
{
    public async Task<AdminOverviewDto> GetOverviewAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        var (_, classId) = await RequireAdminAsync(currentUser, cancellationToken);

        var classInfo = await classes.GetAsync(classId, cancellationToken);
        var members = await users.ListByClassAsync(classId, cancellationToken);
        var bankList = await banks.ListAllAsync(cancellationToken);
        var noteList = await notes.ListAllAsync(cancellationToken);
        var resourceList = await resources.ListAllAsync(cancellationToken);
        var questionCount = await questions.CountAllAsync(cancellationToken);

        return new AdminOverviewDto(
            members.Count,
            classInfo?.AdminIds.Count ?? 0,
            bankList.Count,
            bankList.Count(bank => bank.Visibility == BankVisibility.Public),
            noteList.Count,
            noteList.Count(note => note.Visibility == NoteVisibility.Public),
            resourceList.Count,
            resourceList.Sum(resource => resource.SizeBytes),
            questionCount);
    }

    public async Task<IReadOnlyList<BankDto>> ListBanksAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        return await banks.ListAllAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NoteSummaryDto>> ListNotesAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        return await notes.ListAllAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceDto>> ListResourcesAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        return await resources.ListAllAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AdminMemberDto>> ListMembersAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        var (_, classId) = await RequireAdminAsync(currentUser, cancellationToken);
        var classInfo = await classes.GetAsync(classId, cancellationToken);
        var admins = classInfo?.AdminIds.ToHashSet(StringComparer.Ordinal) ?? [];
        var members = await users.ListByClassAsync(classId, cancellationToken);

        return members
            .Select(member => new AdminMemberDto(
                member.Id,
                member.DisplayName,
                member.AvatarUrl,
                admins.Contains(member.Id)))
            .ToList();
    }

    public async Task DeleteBankAsync(
        string bankId,
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        await banks.DeleteAsAdminAsync(bankId, cancellationToken);
    }

    public async Task DeleteNoteAsync(
        string noteId,
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        await notes.DeleteAsAdminAsync(noteId, cancellationToken);
    }

    public async Task DeleteResourceAsync(
        string resourceId,
        ICurrentUser currentUser,
        CancellationToken cancellationToken = default)
    {
        await RequireAdminAsync(currentUser, cancellationToken);
        await resources.DeleteAsAdminAsync(resourceId, cancellationToken);
    }

    /// <summary>所有管理端点共用的门禁：必须已登录，且是当前班级的管理员。</summary>
    private async Task<(string UserId, string ClassId)> RequireAdminAsync(
        ICurrentUser currentUser,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var classId = currentUser.ClassId;

        if (string.IsNullOrEmpty(classId) || !await classes.IsAdminAsync(classId, userId, cancellationToken))
        {
            throw new ForbiddenException("只有班级管理员可以访问管理后台");
        }

        return (userId, classId);
    }
}
