using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SEBT.Portal.Core.AppSettings;
using SEBT.Portal.Core.Services;

namespace SEBT.Portal.Infrastructure.Services;

/// <summary>
/// Loads the CSV at <see cref="AddressValidationDataSettings.BlockedAddressFilePath"/> while the API starts,
/// so a file that cannot be loaded stops the start instead of failing the first address change.
/// </summary>
internal sealed class BlockedAddressFileStartupLoader(
    IOptionsMonitor<AddressValidationDataSettings> options,
    IServiceProvider services) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.CurrentValue.BlockedAddressFilePath))
        {
            // Resolved here rather than injected, so the other sources still load at the first address check.
            services.GetRequiredService<IBlockedAddressDataSource>();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
