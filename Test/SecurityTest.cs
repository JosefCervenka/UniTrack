using System.Security.Claims;
using System.Text.Json;
using Application.Dtos;
using Application.Services;
using Application.Validations;
using Backend.Controllers;
using Domain;
using Domain.Enums;
using Infrastructure.Contexts;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Test;

public class SecurityTest
{
    [Fact]
    public async Task InvalidLoginReturns401WithUniformMessage()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var controller = fixture.CreateUserController(new DefaultHttpContext());

        var unknownUserResult = await controller.Login(new LoginUser
        {
            Email = "unknown@example.com",
            Password = "CorrectPassword123"
        });
        var wrongPasswordResult = await controller.Login(new LoginUser
        {
            Email = TestFixture.OwnerEmail,
            Password = "WrongPassword123"
        });

        Assert.Equal(StatusCodes.Status401Unauthorized, Assert.IsType<ObjectResult>(unknownUserResult).StatusCode);
        Assert.Equal(StatusCodes.Status401Unauthorized, Assert.IsType<ObjectResult>(wrongPasswordResult).StatusCode);
        Assert.Equal(GetValidationMessage(unknownUserResult), GetValidationMessage(wrongPasswordResult));
    }

    [Fact]
    public async Task UserCannotSeeEditOrDeleteAnotherUsersItem()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var item = await fixture.CreateOwnedItemAsync();
        var controller = fixture.CreateLostItemController(TestFixture.OtherUserEmail);

        var getResult = await controller.GetMineByIdAsync(item.Id);
        var updateResult = await controller.UpdateAsync(new UpdateLostItem
        {
            Id = item.Id,
            Name = "Updated item",
            Description = "Updated description",
            LostLocation = "Updated location",
            StatusId = (int)StatusEnum.Lost
        });
        var deleteResult = await controller.DeleteAsync(item.Id);

        Assert.IsType<NotFoundResult>(getResult);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(updateResult).StatusCode);
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ObjectResult>(deleteResult).StatusCode);

        var unchangedItem = await fixture.Context.LostItem.SingleAsync(x => x.Id == item.Id);
        Assert.Equal("Owner's item", unchangedItem.Name);
    }

    [Fact]
    public async Task LogoutRevokesPreviouslyIssuedSessionCookie()
    {
        await using var fixture = await TestFixture.CreateAsync();
        var token = fixture.JwtService.GenerateToken(TestFixture.OwnerEmail, "USER");
        Assert.NotNull(await fixture.JwtService.ValidateToken(token));

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Headers.Cookie = $"jwt={token}";
        var controller = fixture.CreateUserController(httpContext);

        var result = controller.Logout();

        Assert.IsType<OkResult>(result);
        Assert.Null(await fixture.JwtService.ValidateToken(token));
    }

    private static string? GetValidationMessage(IActionResult actionResult)
    {
        var objectResult = Assert.IsType<ObjectResult>(actionResult);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(objectResult.Value));
        return document.RootElement[0].GetProperty("Message").GetString();
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        public const string OwnerEmail = "owner@example.com";
        public const string OtherUserEmail = "other@example.com";

        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly HashService _hashService;

        private TestFixture(TestAppDbContext context)
        {
            Context = context;
            _httpContextAccessor = new HttpContextAccessor();
            _hashService = new HashService();
            JwtService = new JwtService(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Issuer"] = "unit-test-issuer",
                    ["Jwt:Audience"] = "unit-test-audience",
                    ["Jwt:Secret"] = "a-test-secret-key-that-is-at-least-32-bytes-long"
                })
                .Build());

            Context.User.AddRange(
                CreateUser(OwnerEmail, "owner"),
                CreateUser(OtherUserEmail, "other"));
            Context.Status.AddRange(
                new Status { Id = (int)StatusEnum.Lost, DisplayName = "Lost" },
                new Status { Id = (int)StatusEnum.Found, DisplayName = "Found" });
            Context.SaveChanges();
        }

        public TestAppDbContext Context { get; }
        public JwtService JwtService { get; }

        public static async Task<TestFixture> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;
            var fixture = new TestFixture(new TestAppDbContext(options));
            await fixture.Context.Database.EnsureCreatedAsync();
            return fixture;
        }

        public UserController CreateUserController(HttpContext httpContext)
        {
            _httpContextAccessor.HttpContext = httpContext;
            var service = new UserService(
                Context,
                new CreateUserValidator(Context),
                _hashService,
                JwtService,
                new LoginUserValidator(Context, _hashService),
                _httpContextAccessor,
                new EmbeddingService(null!));
            var controller = new UserController(service)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
            return controller;
        }

        public LostItemController CreateLostItemController(string userEmail)
        {
            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.Email, userEmail)],
                    "Test"))
            };
            _httpContextAccessor.HttpContext = httpContext;

            var service = new LostItemService(
                Context,
                new CreateLostItemValidator(Context),
                _httpContextAccessor,
                new UpdateLostItemValidator(Context, _httpContextAccessor),
                new EmbeddingService(null!),
                new SearchLostItemValidator(Context),
                new SearchLostItemPictureValidator(Context),
                new DeleteLostItemValidator(Context, _httpContextAccessor),
                new ClaimLostItemValidator(Context, _httpContextAccessor));
            return new LostItemController(service)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
        }

        public async Task<LostItem> CreateOwnedItemAsync()
        {
            var owner = await Context.User.SingleAsync(user => user.Email == OwnerEmail);
            var item = new LostItem
            {
                Id = Guid.NewGuid(),
                ReporterId = owner.Id,
                Reporter = owner,
                Name = "Owner's item",
                Desctiption = "Item description",
                LostLocation = "Station",
                StatusId = (int)StatusEnum.Lost,
                Status = await Context.Status.SingleAsync(status => status.Id == (int)StatusEnum.Lost),
                CreatedAt = DateTime.UtcNow
            };

            Context.LostItem.Add(item);
            await Context.SaveChangesAsync();
            return item;
        }

        private User CreateUser(string email, string userName) => new()
        {
            Id = Guid.NewGuid(),
            Email = email,
            UserName = userName,
            GivenName = userName,
            Surname = "Test",
            PhoneNumber = "555-0100",
            PasswordHash = _hashService.HashPassword("CorrectPassword123")
        };

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class TestAppDbContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>().HasKey(user => user.Id);
            modelBuilder.Entity<Status>().HasKey(status => status.Id);
            modelBuilder.Entity<LostItem>(entity =>
            {
                entity.HasKey(item => item.Id);
                entity.Ignore(item => item.Embedding);
                entity.HasOne(item => item.Reporter)
                    .WithMany()
                    .HasForeignKey(item => item.ReporterId);
                entity.HasOne(item => item.Claimer)
                    .WithMany()
                    .HasForeignKey(item => item.ClaimerId);
                entity.HasOne(item => item.Status)
                    .WithMany()
                    .HasForeignKey(item => item.StatusId);
            });
        }
    }
}