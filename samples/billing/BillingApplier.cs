// EXCERPT (unchanged body) from the full private Lintel solution: src/Lintel.Infrastructure/Billing/BillingApplier.cs
// The single writer of plan + subscription state. Fake checkout and signed webhooks both end up here.
// Depends on domain types that are not part of this showcase, so it does not build on its own.

using Lintel.Application.Billing;
using Lintel.Domain;
using Lintel.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Lintel.Infrastructure.Billing;

public sealed class BillingApplier
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly ILogger<BillingApplier> _logger;

    public BillingApplier(IDbContextFactory<AppDbContext> factory, ILogger<BillingApplier> logger)
    {
        _factory = factory;
        _logger = logger;
    }

    public async Task ApplyAsync(string idempotencyKey, BillingEvent evt, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.UsePlatform();

        if (await db.ProcessedWebhooks.AnyAsync(hook => hook.ExternalId == idempotencyKey, cancellationToken))
        {
            _logger.LogInformation("Billing event {EventId} already applied", idempotencyKey);
            return;
        }

        var organization = await db.Organizations.FirstOrDefaultAsync(org => org.Id == evt.OrganizationId, cancellationToken);
        if (organization is null)
        {
            _logger.LogError("Billing event {EventId} referenced unknown organization {OrganizationId}", idempotencyKey, evt.OrganizationId);
            return;
        }

        var entitled = PlanPolicy.IsEntitled(evt.Status);
        var effectivePlan = entitled ? evt.Plan : PlanTier.Free;
        organization.Plan = effectivePlan;

        var subscription = await db.Subscriptions.FirstOrDefaultAsync(sub => sub.OrganizationId == organization.Id, cancellationToken);
        if (subscription is null)
        {
            subscription = new Subscription
            {
                Id = Guid.NewGuid(),
                OrganizationId = organization.Id
            };
            db.Subscriptions.Add(subscription);
        }

        subscription.Plan = effectivePlan;
        subscription.Status = evt.Status;
        subscription.Provider = evt.Provider;
        subscription.ExternalCustomerId = evt.ExternalCustomerId ?? subscription.ExternalCustomerId;
        subscription.ExternalSubscriptionId = evt.ExternalSubscriptionId ?? subscription.ExternalSubscriptionId;
        subscription.CurrentPeriodEnd = evt.CurrentPeriodEnd;
        subscription.UpdatedAt = DateTimeOffset.UtcNow;

        db.ProcessedWebhooks.Add(new ProcessedWebhook
        {
            Id = Guid.NewGuid(),
            ExternalId = idempotencyKey,
            Type = evt.Type,
            ProcessedAt = DateTimeOffset.UtcNow
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("ExternalId", StringComparison.OrdinalIgnoreCase) == true
                                           || ex.InnerException?.Message.Contains("23505", StringComparison.Ordinal) == true)
        {
            _logger.LogInformation(ex, "Billing event {EventId} lost an idempotency race", idempotencyKey);
        }

        _logger.LogInformation("Organization {Slug} is now on the {Plan} plan via {Provider}", organization.Slug, effectivePlan, evt.Provider);
    }
}
