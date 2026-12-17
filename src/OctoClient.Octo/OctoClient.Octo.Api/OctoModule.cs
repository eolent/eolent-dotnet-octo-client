using System;
using Eolent.Kernel.Data;
using Eolent.Kernel.Http;
using Eolent.Kernel.Jobs;
using Eolent.Kernel.Modules;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OctoClient.Octo.Application;
using OctoClient.Octo.Contracts;
using OctoClient.Octo.Infrastructure;

namespace OctoClient.Octo.Api;

/// <summary>
/// The Octo module. Add it with <c>builder.AddModule(new OctoModule())</c>; the application's context must be given the module's model (<c>IModuleModel</c>), which this registers.
/// Map the operations with <c>endpoints.MapEolentOcto()</c> and call <c>AddEolentListQueries()</c> for their cursors.
/// </summary>
public sealed class OctoModule : EolentModule
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, ProductModel>());
        services.TryAddScoped<IProductStore, EfProductStore>();
        services.TryAddScoped<ProductService>();

        // Other modules use this one only through its Contracts project (ADR 0009).
        services.TryAddScoped<IProductLookup>(static provider => provider.GetRequiredService<ProductService>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, ProductOptionModel>());
        services.TryAddScoped<IProductOptionStore, EfProductOptionStore>();
        services.TryAddScoped<ProductOptionService>();
        services.TryAddScoped<IProductOptionLookup>(static provider => provider.GetRequiredService<ProductOptionService>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, ProductUnitModel>());
        services.TryAddScoped<IProductUnitStore, EfProductUnitStore>();
        services.TryAddScoped<ProductUnitService>();
        services.TryAddScoped<IProductUnitLookup>(static provider => provider.GetRequiredService<ProductUnitService>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, AvailabilitySlotModel>());
        services.TryAddScoped<IAvailabilitySlotStore, EfAvailabilitySlotStore>();
        services.TryAddScoped<AvailabilitySlotService>();
        services.TryAddScoped<IAvailabilitySlotLookup>(static provider => provider.GetRequiredService<AvailabilitySlotService>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, BookingModel>());
        services.TryAddScoped<IBookingStore, EfBookingStore>();
        services.TryAddScoped<BookingService>();
        services.TryAddScoped<IBookingLookup>(static provider => provider.GetRequiredService<BookingService>());

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IModuleModel, BookingUnitItemModel>());
        services.TryAddScoped<IBookingUnitItemStore, EfBookingUnitItemStore>();
        services.TryAddScoped<BookingUnitItemService>();
        services.TryAddScoped<IBookingUnitItemLookup>(static provider => provider.GetRequiredService<BookingUnitItemService>());
        services.AddEolentHttpClient<ISupplierClient, SupplierClient>(SupplierClient.Name, static o =>
        {
            o.BaseAddressSetting = SupplierClient.BaseAddressSetting;
            o.Authentication = OutgoingAuthentication.Bearer(SupplierClient.ApiKeySetting);
            // OCTO wants Octo-Capabilities on every request, empty when none are asked for; Octo-Env: test while the test mode is on (both read per request).
            o.OptionalHeaderSettings["Octo-Capabilities"] = OctoSettings.Capabilities;
            o.ConditionalHeaders.Add(new ConditionalHeader("Octo-Env", "test", OctoSettings.TestMode));
            o.Headers["Accept"] = "application/json";
        });

        // The mirror's bulk store and the use cases that call the supplier.
        services.TryAddScoped<IOctoMirrorStore, EfOctoMirrorStore>();
        services.TryAddScoped<ProductSync>();
        services.TryAddScoped<AvailabilityRefresh>();
        services.TryAddScoped<BookingWorkflow>();
        services.TryAddScoped<ProductOptionRefreshAvailabilityAction>();
        services.TryAddScoped<BookingReserveAction>();
        services.TryAddScoped<BookingExtendAction>();
        services.TryAddScoped<BookingReadBackAction>();
        services.TryAddScoped<BookingMarkFailedAction>();
        services.TryAddScoped<BookingConfirmAction>();
        services.TryAddScoped<BookingCancelAction>();
        services.AddEolentJob<ProductsSyncJob>(ProductsSyncJob.Name);
        services.AddEolentJob<AvailabilityRefreshJob>(AvailabilityRefreshJob.Name);
        services.AddEolentJob<BookingsReadBackJob>(BookingsReadBackJob.Name);
    }
}
