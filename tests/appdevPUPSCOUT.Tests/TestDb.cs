using System.Security.Claims;
using System.Threading.Channels;
using appdevPUPSCOUT.Controllers;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;

namespace appdevPUPSCOUT.Tests;

public sealed record LocationSeed(Building Building, Floor Floor, Room Room, Equipment Equipment);

public sealed class TestDb : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;
    private readonly SqliteConnection _connection;
    private readonly string? _databasePath;

    public ApplicationDbContext Db { get; }
    public UserManager<ApplicationUser> UserManager { get; }
    public RoleManager<IdentityRole> RoleManager { get; }
    public AuditService AuditService { get; }
    public NotificationService NotificationService { get; }
    public PriorityService PriorityService { get; }
    public RoutingService RoutingService { get; }
    public PersonnelAvailabilityService AvailabilityService { get; }
    public TicketWorkflowService Workflow { get; }
    public IEmailQueue EmailQueue { get; } = new TestEmailQueue();
    public IConfiguration Configuration { get; }
    public TestWebHostEnvironment Environment { get; } = new();
    public IServiceScopeFactory ScopeFactory => _provider.GetRequiredService<IServiceScopeFactory>();

    public TestDb() : this(useFileDatabase: false)
    {
    }

    public TestDb(bool useFileDatabase)
    {
        if (useFileDatabase)
        {
            _databasePath = Path.Combine(Path.GetTempPath(), $"pupscout-tests-{Guid.NewGuid():N}.db");
            _connection = new SqliteConnection();
        }
        else
        {
            _connection = new SqliteConnection("Data Source=:memory:");
            _connection.Open();
        }

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>(options =>
        {
            if (_databasePath is null)
            {
                options.UseSqlite(_connection);
            }
            else
            {
                options.UseSqlite($"Data Source={_databasePath};Default Timeout=30");
            }
        });
        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 1;
                options.User.RequireUniqueEmail = false;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        _provider = services.BuildServiceProvider();
        _scope = _provider.CreateScope();
        Db = _scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Db.Database.EnsureCreated();

        UserManager = _scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        RoleManager = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        Configuration = new ConfigurationBuilder().Build();

        AuditService = new AuditService(Db);
        NotificationService = new NotificationService(Db, UserManager, EmailQueue, NullLogger<NotificationService>.Instance);
        PriorityService = new PriorityService(Db, Configuration, AuditService);
        RoutingService = new RoutingService(UserManager, Db, Configuration);
        Workflow = new TicketWorkflowService(
            Db,
            new TrackingNumberGenerator(),
            RoutingService,
            PriorityService,
            AuditService,
            NotificationService,
            UserManager);
        AvailabilityService = new PersonnelAvailabilityService(
            Db,
            UserManager,
            AuditService,
            NotificationService,
            Workflow);
    }

    public async Task<ApplicationUser> CreateUserAsync(string email, params string[] roles)
    {
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            IsDeactivated = false
        };

        var result = await UserManager.CreateAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Description)));
        }

        foreach (var role in roles)
        {
            if (!await RoleManager.RoleExistsAsync(role))
            {
                await RoleManager.CreateAsync(new IdentityRole(role));
            }

            await UserManager.AddToRoleAsync(user, role);
        }

        return user;
    }

    public async Task<ApplicationUser> CreatePersonnelAsync(
        string email,
        string role,
        PersonnelAvailability availability = PersonnelAvailability.Available,
        int? maxOpenTickets = null)
    {
        var user = await CreateUserAsync(email, role);
        user.Availability = availability;
        user.MaxOpenTickets = maxOpenTickets;
        await UserManager.UpdateAsync(user);
        return user;
    }

    public IServiceScope CreateServiceScope() => _provider.CreateScope();

    public TicketWorkflowService CreateWorkflowForScope(IServiceScope scope)
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var audit = new AuditService(db);
        var notifications = new NotificationService(db, userManager, EmailQueue, NullLogger<NotificationService>.Instance);
        var routing = new RoutingService(userManager, db, Configuration);
        var priority = new PriorityService(db, Configuration, audit);
        return new TicketWorkflowService(
            db,
            new TrackingNumberGenerator(),
            routing,
            priority,
            audit,
            notifications,
            userManager);
    }

    public async Task<LocationSeed> CreateRoomAsync(
        string roomName = "Test Room",
        string equipmentName = "Test Equipment",
        bool isSafetyHazard = false)
    {
        var building = new Building { Name = $"Test Building {Guid.NewGuid():N}" };
        Db.Buildings.Add(building);
        await Db.SaveChangesAsync();

        var floor = new Floor { Name = $"Test Floor {Guid.NewGuid():N}", BuildingId = building.Id };
        Db.Floors.Add(floor);
        await Db.SaveChangesAsync();

        var room = new Room { Name = roomName, FloorId = floor.Id, IsActive = true };
        Db.Rooms.Add(room);
        await Db.SaveChangesAsync();

        var equipment = new Equipment { Name = equipmentName, RoomId = room.Id, IsSafetyHazard = isSafetyHazard };
        Db.Equipment.Add(equipment);
        await Db.SaveChangesAsync();

        return new LocationSeed(building, floor, room, equipment);
    }

    public async Task<Ticket> CreateTicketAsync(
        ApplicationUser reporter,
        Room room,
        Equipment equipment,
        TicketStatus status = TicketStatus.Pending,
        TicketPriority priority = TicketPriority.Medium,
        ApplicationUser? assignee = null,
        TicketCategory category = TicketCategory.Facility,
        bool priorityIsManual = false,
        string? trackingNumber = null,
        TicketPriority? suggestedPriority = null,
        string? suggestedPriorityReason = null,
        bool needsReview = false,
        bool needsAssignment = false,
        DateTime? createdAt = null)
    {
        var ticket = new Ticket
        {
            TrackingNumber = trackingNumber ?? Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            Category = category,
            RoomId = room.Id,
            EquipmentId = equipment.Id,
            Description = "Test ticket description.",
            ReporterId = reporter.Id,
            Status = status,
            Priority = priority,
            SuggestedPriority = suggestedPriority ?? priority,
            SuggestedPriorityReason = suggestedPriorityReason,
            NeedsReview = needsReview,
            NeedsAssignment = needsAssignment,
            PriorityIsManual = priorityIsManual,
            AssigneeId = assignee?.Id,
            CreatedAt = createdAt ?? DateTime.UtcNow
        };

        Db.Tickets.Add(ticket);
        await Db.SaveChangesAsync();
        return ticket;
    }

    public async Task<Ticket> CreateOtherTicketAsync(
        ApplicationUser reporter,
        Room room,
        string otherName,
        TicketStatus status = TicketStatus.Pending,
        TicketPriority priority = TicketPriority.Medium,
        ApplicationUser? assignee = null,
        TicketCategory category = TicketCategory.Facility,
        bool priorityIsManual = false,
        string? trackingNumber = null,
        TicketPriority? suggestedPriority = null,
        string? suggestedPriorityReason = null,
        bool needsReview = false,
        bool needsAssignment = false)
    {
        var cleanedOtherName = EquipmentKey.CleanOtherName(otherName);
        var ticket = new Ticket
        {
            TrackingNumber = trackingNumber ?? Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            Category = category,
            RoomId = room.Id,
            EquipmentId = null,
            OtherEquipmentName = cleanedOtherName,
            OtherEquipmentNameNormalized = EquipmentKey.NormalizeOtherName(cleanedOtherName),
            Description = "Test ticket description.",
            ReporterId = reporter.Id,
            Status = status,
            Priority = priority,
            SuggestedPriority = suggestedPriority ?? priority,
            SuggestedPriorityReason = suggestedPriorityReason,
            NeedsReview = needsReview,
            NeedsAssignment = needsAssignment,
            PriorityIsManual = priorityIsManual,
            AssigneeId = assignee?.Id,
            CreatedAt = DateTime.UtcNow
        };

        Db.Tickets.Add(ticket);
        await Db.SaveChangesAsync();
        return ticket;
    }

    public TicketsController CreateTicketsController(ApplicationUser user, params string[] roles)
    {
        var httpContext = new DefaultHttpContext { User = BuildPrincipal(user, roles) };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ControllerActionDescriptor());
        var controller = new TicketsController(
            Db,
            UserManager,
            Workflow,
            new TestEmailSender(),
            AuditService,
            NotificationService,
            new LookupCacheService(Db, new MemoryCache(new MemoryCacheOptions())),
            new ReportSubmissionLimiter())
        {
            ControllerContext = new ControllerContext(actionContext),
            Url = new FakeUrlHelper(actionContext),
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };

        return controller;
    }

    public NotificationsController CreateNotificationsController(ApplicationUser user, params string[] roles)
    {
        var httpContext = new DefaultHttpContext { User = BuildPrincipal(user, roles) };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ControllerActionDescriptor());
        return new NotificationsController(Db, UserManager)
        {
            ControllerContext = new ControllerContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };
    }

    public AdminController CreateAdminController(ApplicationUser user, params string[] roles)
    {
        return CreateAdminController(user, roles, null, null);
    }

    public AdminController CreateAdminController(
        ApplicationUser user,
        string[] roles,
        LookupCacheService? lookupCacheService,
        IServiceScope? scope = null)
    {
        var db = scope?.ServiceProvider.GetRequiredService<ApplicationDbContext>() ?? Db;
        var userManager = scope?.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>() ?? UserManager;
        var roleManager = scope?.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>() ?? RoleManager;
        var audit = scope is null ? AuditService : new AuditService(db);
        var notifications = scope is null
            ? NotificationService
            : new NotificationService(db, userManager, EmailQueue, NullLogger<NotificationService>.Instance);
        var routing = scope is null ? RoutingService : new RoutingService(userManager, db, Configuration);
        var priority = scope is null ? PriorityService : new PriorityService(db, Configuration, audit);
        var workflow = scope is null
            ? Workflow
            : new TicketWorkflowService(
                db,
                new TrackingNumberGenerator(),
                routing,
                priority,
                audit,
                notifications,
                userManager);
        var availability = scope is null
            ? AvailabilityService
            : new PersonnelAvailabilityService(db, userManager, audit, notifications, workflow);
        var lookup = lookupCacheService ?? new LookupCacheService(db, new MemoryCache(new MemoryCacheOptions()));
        var httpContext = new DefaultHttpContext { User = BuildPrincipal(user, roles) };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ControllerActionDescriptor());
        return new AdminController(
            userManager,
            roleManager,
            db,
            new TestEmailSender(),
            audit,
            workflow,
            notifications,
            routing,
            availability,
            lookup,
            Configuration,
            NullLogger<AdminController>.Instance,
            EmailQueue)
        {
            ControllerContext = new ControllerContext(actionContext),
            Url = new FakeUrlHelper(actionContext),
            TempData = new TempDataDictionary(httpContext, new TestTempDataProvider())
        };
    }

    public static ClaimsPrincipal BuildPrincipal(ApplicationUser user, params string[] roles)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.Email ?? user.UserName ?? user.Id)
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    public async ValueTask DisposeAsync()
    {
        await Db.DisposeAsync();
        _scope.Dispose();
        await _provider.DisposeAsync();
        await _connection.DisposeAsync();
        SqliteConnection.ClearAllPools();

        if (_databasePath is not null && File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }
}

public sealed class TestWebHostEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "Tests";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = Path.GetTempPath();
    public string EnvironmentName { get; set; } = "Development";
    public string ContentRootPath { get; set; } = Path.GetTempPath();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}

public sealed class TestEmailSender : Microsoft.AspNetCore.Identity.UI.Services.IEmailSender
{
    public Task SendEmailAsync(string email, string subject, string htmlMessage) => Task.CompletedTask;
}

public sealed class TestEmailQueue : IEmailQueue
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateUnbounded<EmailMessage>();

    public ChannelReader<EmailMessage> Reader => _channel.Reader;

    public async ValueTask<bool> EnqueueAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        await _channel.Writer.WriteAsync(message, cancellationToken);
        return true;
    }

    public void Complete() => _channel.Writer.TryComplete();
}

public sealed class TestTempDataProvider : ITempDataProvider
{
    public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

    public void SaveTempData(HttpContext context, IDictionary<string, object> values)
    {
    }
}

public sealed class FakeUrlHelper(ActionContext actionContext) : IUrlHelper
{
    public ActionContext ActionContext { get; } = actionContext;

    public string? Action(UrlActionContext actionContext)
    {
        if (!string.Equals(actionContext.Action, "Details", StringComparison.Ordinal))
        {
            return null;
        }

        var id = actionContext.Values?.GetType().GetProperty("id")?.GetValue(actionContext.Values);
        return $"/Tickets/Details/{id}";
    }

    public string? Content(string? contentPath) => contentPath;

    public bool IsLocalUrl(string? url) => url?.StartsWith("/", StringComparison.Ordinal) == true;

    public string? Link(string? routeName, object? values) => null;

    public string? RouteUrl(UrlRouteContext routeContext) => null;
}
