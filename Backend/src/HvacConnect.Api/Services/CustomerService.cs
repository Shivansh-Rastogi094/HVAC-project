using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Canonical customer registry and vendor (brand) accounts.</summary>
public sealed class CustomerService(IUnitOfWork uow) : ICustomerService
{
    public async Task<ServiceResult<IReadOnlyList<CustomerListItemResponse>>> ListAsync(int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var customers = await DataScope.Customers(uow, actor).OrderBy(x => x.CustomerName).Select(x => new CustomerListItemResponse
        {
            Id = x.Id, CanonicalCode = x.CanonicalCode, CustomerName = x.CustomerName, CustomerType = x.CustomerType,
            PrimaryContactName = x.PrimaryContactName, PrimaryContactEmail = x.PrimaryContactEmail,
            PrimaryContactPhone = x.PrimaryContactPhone, BillingAddress = x.BillingAddress, Status = x.Status
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<CustomerListItemResponse>>.Ok(customers);
    }

    public async Task<ServiceResult<IReadOnlyList<BrandAccountResponse>>> ListBrandAccountsAsync(int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var accounts = await DataScope.BrandAccounts(uow, actor).Include(x => x.CanonicalCustomer).Include(x => x.Vendor).Select(x => new BrandAccountResponse
        {
            Id = x.Id, CanonicalCustomerId = x.CanonicalCustomerId, CanonicalCode = x.CanonicalCustomer!.CanonicalCode, VendorId = x.VendorId,
            VendorCode = x.Vendor!.VendorCode, VendorName = x.Vendor.BrandName, LocalAccountNumber = x.LocalAccountNumber, AccountStatus = x.AccountStatus
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<BrandAccountResponse>>.Ok(accounts);
    }

    public async Task<ServiceResult<CustomerResponse>> CreateAsync(CustomerCreateRequest x)
    {
        var nameCheck = InputValidator.ValidateOrganizationName(x.CustomerName, "Customer name", 2, 150);
        if (!nameCheck.isValid) return ServiceError.Validation("customerName", nameCheck.errorMessage);
        var customer = new CanonicalCustomer
        {
            CanonicalCode = x.CanonicalCode, CustomerName = x.CustomerName.Trim(), NormalizedName = x.CustomerName.Trim().ToUpper(),
            CustomerType = x.CustomerType, PrimaryContactName = x.PrimaryContactName, PrimaryContactEmail = x.PrimaryContactEmail,
            PrimaryContactPhone = x.PrimaryContactPhone, BillingAddress = x.BillingAddress
        };
        uow.CanonicalCustomers.Add(customer);
        await uow.SaveChangesAsync();
        return ServiceResult<CustomerResponse>.Created($"/api/customers/{customer.Id}", customer.ToCustomerResponse());
    }
}
