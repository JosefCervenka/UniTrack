using System.Security.Claims;
using Application.Dtos;
using FluentValidation;
using Infrastructure.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Application.Validations;

public class ClaimLostItemValidator : AbstractValidator<SearchLostItem>
{
    private readonly AppDbContext _context;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ClaimLostItemValidator(AppDbContext context, IHttpContextAccessor httpContextAccessor)
    {
        _context = context;
        _httpContextAccessor = httpContextAccessor;

        RuleFor(x => x.Id)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Item id is required.")
            .WithErrorCode("400")
            .WithState(x => new { HttpStatus = 400, Field = nameof(x.Id), Reason = "Required" })
            .MustAsync(ItemExistsAsync)
            .WithMessage("Item with the given id does not exist.")
            .WithErrorCode("404")
            .WithState(x => new { HttpStatus = 404, Field = nameof(x.Id), Reason = "NotFound" })
            .MustAsync(CurrentUserExistsAsync)
            .WithMessage("The authenticated user could not be found.")
            .WithErrorCode("401")
            .WithState(x => new { HttpStatus = 401, Field = nameof(x.Id), Reason = "Unauthorized" })
            .MustAsync(ItemIsNotOwnedByCurrentUserAsync)
            .WithMessage("You cannot claim your own item.")
            .WithErrorCode("403")
            .WithState(x => new { HttpStatus = 403, Field = nameof(x.Id), Reason = "Forbidden" })
            .MustAsync(ItemIsUnclaimedAsync)
            .WithMessage("This item has already been claimed.")
            .WithErrorCode("409")
            .WithState(x => new { HttpStatus = 409, Field = nameof(x.Id), Reason = "AlreadyClaimed" });
    }

    private Task<bool> ItemExistsAsync(Guid id, CancellationToken cancellationToken) =>
        _context.LostItem.AnyAsync(item => item.Id == id, cancellationToken);

    private Task<bool> CurrentUserExistsAsync(Guid _, CancellationToken cancellationToken)
    {
        var email = GetCurrentUserEmail();
        return !string.IsNullOrWhiteSpace(email)
            ? _context.User.AnyAsync(user => user.Email == email, cancellationToken)
            : Task.FromResult(false);
    }

    private Task<bool> ItemIsNotOwnedByCurrentUserAsync(Guid id, CancellationToken cancellationToken)
    {
        var email = GetCurrentUserEmail();
        return !string.IsNullOrWhiteSpace(email)
            ? _context.LostItem.AnyAsync(item => item.Id == id && item.Reporter.Email != email, cancellationToken)
            : Task.FromResult(false);
    }

    private Task<bool> ItemIsUnclaimedAsync(Guid id, CancellationToken cancellationToken) =>
        _context.LostItem.AnyAsync(item => item.Id == id && item.ClaimerId == null, cancellationToken);

    private string? GetCurrentUserEmail() =>
        _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;
}