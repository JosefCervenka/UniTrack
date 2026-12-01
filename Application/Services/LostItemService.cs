using System.Security.Claims;
using System.Text;
using Application.Dtos;
using Application.Validations;
using Domain;
using Domain.Enums;
using FluentValidation;
using Infrastructure.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace Application.Services;

public class LostItemService
{
    private readonly AppDbContext _context;
    private readonly IValidator<CreateLostItem> _createLostItemValidator;
    private readonly IValidator<UpdateLostItem> _updateLostItemValidator;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly EmbeddingService _embeddingService;
    private readonly SearchLostItemValidator _searchLostItemValidator;
    private readonly SearchLostItemPictureValidator _searchLostItemPictureValidator;
    private readonly DeleteLostItemValidator _deleteLostItemValidator;
    private readonly ClaimLostItemValidator _claimLostItemValidator;

    public LostItemService(AppDbContext context, IValidator<CreateLostItem> createLostItemValidator,
        IHttpContextAccessor httpContextAccessor, IValidator<UpdateLostItem> updateLostItemValidator,
        EmbeddingService embeddingService, SearchLostItemValidator searchLostItemValidator,
        SearchLostItemPictureValidator searchLostItemPictureValidator,
        DeleteLostItemValidator deleteLostItemValidator,
        ClaimLostItemValidator claimLostItemValidator)
    {
        _context = context;
        _createLostItemValidator = createLostItemValidator;
        _httpContextAccessor = httpContextAccessor;
        _updateLostItemValidator = updateLostItemValidator;
        _embeddingService = embeddingService;
        _searchLostItemValidator = searchLostItemValidator;
        _searchLostItemPictureValidator = searchLostItemPictureValidator;
        _deleteLostItemValidator = deleteLostItemValidator;
        _claimLostItemValidator = claimLostItemValidator;
    }

    private async Task<Vector> Embedding(LostItem lostItem)
    {
        var stringBuilder = new StringBuilder();
        stringBuilder.AppendLine(lostItem.Name);
        stringBuilder.AppendLine(lostItem.Desctiption);
        stringBuilder.AppendLine(lostItem.LostLocation);
        var stringForEmbedding = stringBuilder.ToString();
        return await _embeddingService.EmbedToPgVectorAsync(stringForEmbedding);
    }

    private static ReadLostItem MapToReadLostItem(LostItem lostItem)
    {
        return new ReadLostItem
        {
            Id = lostItem.Id,
            Name = lostItem.Name,
            Description = lostItem.Desctiption,
            LostLocation = lostItem.LostLocation,
            GivenName = lostItem.Reporter.GivenName,
            Surname = lostItem.Reporter.Surname,
            OwnerId = lostItem.ReporterId,
            StatusId = lostItem.StatusId,
            Status = lostItem.Status.DisplayName,
            CreatedAt = lostItem.CreatedAt,
            ClaimerGivenName = lostItem.Claimer?.GivenName,
            ClaimerSurname = lostItem.Claimer?.Surname,
            ClaimerEmail = lostItem.Claimer?.Email,
            ClaimerPhoneNumber = lostItem.Claimer?.PhoneNumber
        };
    }

    public async Task<byte[]?> GetPictureAsync(Guid id)
    {
        await _searchLostItemPictureValidator.ValidateAndThrowAsync(new SearchLostItem()
        {
            Id = id
        });

        var image = await _context.LostItem
            .Select(x => new { x.Id, x.Image })
            .FirstOrDefaultAsync(x => x.Id == id);

        return image?.Image;
    }

    public async Task<ReadLostItem> GetAsync(Guid id)
    {
        await _searchLostItemValidator.ValidateAndThrowAsync(new SearchLostItem()
        {
            Id = id
        });

        var lostItem = await _context.LostItem
            .Include(x => x.Reporter)
            .Include(x => x.Status)
            .FirstAsync(x => x.Id == id);

        return MapToReadLostItem(lostItem);
    }

    public async Task DeleteAsync(Guid id)
    {
        await _deleteLostItemValidator.ValidateAndThrowAsync(new SearchLostItem()
        {
            Id = id
        });

        var lostItem = await _context.LostItem
            .FirstAsync(x => x.Id == id);

        _context.LostItem.Remove(lostItem);

        await _context.SaveChangesAsync();
    }

    public async Task ClaimAsync(Guid id)
    {
        var searchLostItem = new SearchLostItem { Id = id };
        await _claimLostItemValidator.ValidateAndThrowAsync(searchLostItem);

        var email = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value
                    ?? throw new UnauthorizedAccessException("User is not authorized.");
        var claimerId = await _context.User
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .SingleAsync();

        var updatedCount = await _context.LostItem
            .Where(item => item.Id == id && item.ClaimerId == null && item.ReporterId != claimerId)
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.ClaimerId, claimerId));

        if (updatedCount == 0)
        {
            await _claimLostItemValidator.ValidateAndThrowAsync(searchLostItem);
            throw new InvalidOperationException("The item could not be claimed.");
        }
    }

    public async Task ReturnAsync(Guid id)
    {
        var email = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new UnauthorizedAccessException("User is not authorized.");
        }

        var reporterId = await _context.User
            .Where(user => user.Email == email)
            .Select(user => (Guid?)user.Id)
            .SingleOrDefaultAsync();

        if (reporterId is null)
        {
            throw new UnauthorizedAccessException("User is not authorized.");
        }

        var item = await _context.LostItem
            .FirstOrDefaultAsync(lostItem => lostItem.Id == id);

        ValidateCanReturn(item, reporterId.Value);

        var updatedCount = await _context.LostItem
            .Where(lostItem =>
                lostItem.Id == id &&
                lostItem.ReporterId == reporterId.Value &&
                lostItem.ClaimerId != null &&
                (lostItem.StatusId == (int)StatusEnum.Lost || lostItem.StatusId == (int)StatusEnum.Found))
            .ExecuteUpdateAsync(update => update.SetProperty(
                lostItem => lostItem.StatusId,
                (int)StatusEnum.Returned));

        if (updatedCount == 0)
        {
            var currentItem = await _context.LostItem
                .FirstOrDefaultAsync(lostItem => lostItem.Id == id);
            ValidateCanReturn(currentItem, reporterId.Value);
            throw CreateReturnValidationException(
                "The item could not be marked as returned.",
                409,
                "Conflict");
        }
    }

    private static void ValidateCanReturn(LostItem? item, Guid reporterId)
    {
        if (item is null)
        {
            throw CreateReturnValidationException("Item with the given id does not exist.", 404, "NotFound");
        }

        if (item.ReporterId != reporterId)
        {
            throw CreateReturnValidationException("You are not allowed to return this item.", 403, "Forbidden");
        }

        if (item.ClaimerId is null)
        {
            throw CreateReturnValidationException("The item has not been claimed yet.", 409, "NotClaimed");
        }

        if (item.StatusId != (int)StatusEnum.Lost && item.StatusId != (int)StatusEnum.Found)
        {
            throw CreateReturnValidationException(
                "Only lost or found items can be marked as returned.",
                409,
                "InvalidStatus");
        }
    }

    private static ValidationException CreateReturnValidationException(string message, int statusCode, string reason)
    {
        return new ValidationException(
        [
            new FluentValidation.Results.ValidationFailure(nameof(SearchLostItem.Id), message)
            {
                ErrorCode = statusCode.ToString(),
                CustomState = new { HttpStatus = statusCode, Field = nameof(SearchLostItem.Id), Reason = reason }
            }
        ]);
    }


    public async Task<ReadLostItem[]> GetAllAsync(
        string? search,
        int take,
        int skip,
        int statusId = (int)StatusEnum.Lost)
    {
        IQueryable<LostItem> query = _context.LostItem
            .Include(x => x.Reporter)
            .Include(x => x.Status)
            .Where(x => x.StatusId == statusId && x.ClaimerId == null);

        var currentUserEmail = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;
        if (!string.IsNullOrWhiteSpace(currentUserEmail))
        {
            query = query.Where(x => x.Reporter.Email != currentUserEmail);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchVector = await _embeddingService.EmbedToPgVectorAsync(search);
            query = query.OrderBy(x => x.Embedding!.CosineDistance(searchVector));
        }
        else
        {
            query = query.OrderByDescending(x => x.CreatedAt);
        }

        var lostItems = await query
            .Skip(skip)
            .Take(take)
            .ToArrayAsync();

        return lostItems.Select(MapToReadLostItem).ToArray();
    }

    public async Task<ReadLostItem[]> GetMineAsync(int take, int skip)
    {
        var email = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new UnauthorizedAccessException("User is not authorized.");
        }

        var lostItems = await _context.LostItem
            .Include(x => x.Reporter)
            .Include(x => x.Claimer)
            .Include(x => x.Status)
            .Where(x => x.Reporter.Email == email &&
                        (x.StatusId == (int)StatusEnum.Lost || x.StatusId == (int)StatusEnum.Found))
            .OrderByDescending(x => x.CreatedAt)
            .Skip(skip)
            .Take(take)
            .ToArrayAsync();

        return lostItems.Select(MapToReadLostItem).ToArray();
    }

    public async Task<ReadLostItem?> GetMineAsync(Guid id)
    {
        var email = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new UnauthorizedAccessException("User is not authorized.");
        }

        var lostItem = await _context.LostItem
            .Include(x => x.Reporter)
            .Include(x => x.Claimer)
            .Include(x => x.Status)
            .FirstOrDefaultAsync(x => x.Id == id && x.Reporter.Email == email);

        return lostItem is null ? null : MapToReadLostItem(lostItem);
    }

    public async Task UpdateAsync(UpdateLostItem updateLostItem)
    {
        await _updateLostItemValidator.ValidateAndThrowAsync(updateLostItem);

        var email = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.Email)?.Value;

        if (email is null)
            throw new Exception("User not found");

        var ownerId = _context.User.FirstOrDefault(X => X.Email == email)?.Id;

        if (ownerId is null)
            throw new Exception("User not found");

        var item = _context.LostItem.FirstOrDefault(X => X.Id == updateLostItem.Id);

        if (ownerId != item!.ReporterId)
            throw new Exception("User not found");

        item.Name = updateLostItem.Name;
        item.LostLocation = updateLostItem.LostLocation;
        item.Desctiption = updateLostItem.Description;
        item.StatusId = updateLostItem.StatusId;
        if (updateLostItem.Image is not null)
        {
            item.Image = updateLostItem.Image;
        }

        item.Embedding = await Embedding(item);

        await _context.SaveChangesAsync();
    }

    public async Task CreateAsync(CreateLostItem createLostItem)
    {
        await _createLostItemValidator.ValidateAndThrowAsync(createLostItem);

        var principal = _httpContextAccessor?.HttpContext?.User;

        var email = principal?.FindFirst(ClaimTypes.Email)?.Value;

        if (email is null)
            throw new Exception("User not found");

        var ownerId = _context.User.FirstOrDefault(X => X.Email == email)?.Id;

        if (ownerId is null)
            throw new Exception("User not found");

        var lostItem = new LostItem()
        {
            Name = createLostItem.Name,
            LostLocation = createLostItem.LostLocation,
            Desctiption = createLostItem.Description,
            Image = createLostItem.Image,
            StatusId = createLostItem.StatusId,
            ReporterId = (Guid)ownerId,
            CreatedAt = DateTime.UtcNow
        };

        lostItem.Embedding = await Embedding(lostItem);

        _context.LostItem.Add(lostItem);

        await _context.SaveChangesAsync();
    }
    
}