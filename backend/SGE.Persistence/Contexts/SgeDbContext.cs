using Microsoft.EntityFrameworkCore;

using SGE.Domain.Entities.Administration;

using SGE.Domain.Entities.Catalog;
using SGE.Domain.Entities.Purchasing;
using SGE.Domain.Entities.Companies;

namespace SGE.Persistence.Contexts;

public class SgeDbContext : DbContext
{
    public SgeDbContext(DbContextOptions<SgeDbContext> options)
        : base(options)
    {
    }

    // Administration
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();

    // Companies
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Work> Works => Set<Work>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();

    // Catalog
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<UnitOfMeasure> UnitOfMeasures => Set<UnitOfMeasure>();

    // Purchasing
    public DbSet<PurchaseRequest> PurchaseRequests => Set<PurchaseRequest>();
    public DbSet<PurchaseRequestItem> PurchaseRequestItems => Set<PurchaseRequestItem>();

    public DbSet<WorkflowReturn> WorkflowReturns => Set<WorkflowReturn>();
    public DbSet<Quotation> Quotations => Set<Quotation>();
    public DbSet<QuotationItem> QuotationItems => Set<QuotationItem>();
    public DbSet<QuotationSupplierOffer> QuotationSupplierOffers => Set<QuotationSupplierOffer>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderItem> PurchaseOrderItems => Set<PurchaseOrderItem>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptItem> ReceiptItems => Set<ReceiptItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();
    public DbSet<ServiceOrderAmendment> ServiceOrderAmendments => Set<ServiceOrderAmendment>();
    public DbSet<ServiceOrderAmendmentAttachment> ServiceOrderAmendmentAttachments => Set<ServiceOrderAmendmentAttachment>();
    public DbSet<ServiceMeasurement> ServiceMeasurements => Set<ServiceMeasurement>();
    public DbSet<ServiceOrderPayment> ServiceOrderPayments => Set<ServiceOrderPayment>();
    public DbSet<ServiceAdvancePaymentRequest> ServiceAdvancePaymentRequests => Set<ServiceAdvancePaymentRequest>();
    public DbSet<ServiceOrderAttachment> ServiceOrderAttachments => Set<ServiceOrderAttachment>();
    public DbSet<PaymentAttachment> PaymentAttachments => Set<PaymentAttachment>();
    public DbSet<QuotationAttachment> QuotationAttachments => Set<QuotationAttachment>();
    public DbSet<ServiceOrderPaymentAttachment> ServiceOrderPaymentAttachments => Set<ServiceOrderPaymentAttachment>();
    public DbSet<ServiceMeasurementAttachment> ServiceMeasurementAttachments => Set<ServiceMeasurementAttachment>();

    public DbSet<Approval> Approvals => Set<Approval>();
    public DbSet<ApprovalHistory> ApprovalHistories => Set<ApprovalHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SgeDbContext).Assembly);

        modelBuilder.Entity<PurchaseRequest>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<Quotation>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<PurchaseOrder>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<ServiceOrder>().HasQueryFilter(x => !x.IsDeleted);
        modelBuilder.Entity<PurchaseRequestItem>().HasQueryFilter(x => !x.PurchaseRequest.IsDeleted);
        modelBuilder.Entity<QuotationItem>().HasQueryFilter(x => !x.Quotation.IsDeleted);
        modelBuilder.Entity<QuotationAttachment>().HasQueryFilter(x => !x.Quotation.IsDeleted);
        modelBuilder.Entity<QuotationSupplierOffer>().HasQueryFilter(x => !x.Quotation.IsDeleted);
        modelBuilder.Entity<PurchaseOrderItem>().HasQueryFilter(x => !x.PurchaseOrder.IsDeleted);
        modelBuilder.Entity<Payment>().HasQueryFilter(x => !x.PurchaseOrder.IsDeleted);
        modelBuilder.Entity<PaymentAttachment>().HasQueryFilter(x => !x.Payment.PurchaseOrder.IsDeleted);
        modelBuilder.Entity<Receipt>().HasQueryFilter(x => !x.PurchaseOrder.IsDeleted);
        modelBuilder.Entity<ReceiptItem>().HasQueryFilter(x => !x.Receipt.PurchaseOrder.IsDeleted);
        modelBuilder.Entity<ServiceAdvancePaymentRequest>().HasQueryFilter(x => !x.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceMeasurement>().HasQueryFilter(x => !x.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceMeasurementAttachment>().HasQueryFilter(x => !x.ServiceMeasurement.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceOrderAmendment>().HasQueryFilter(x => !x.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceOrderAmendmentAttachment>().HasQueryFilter(x => !x.Amendment.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceOrderAttachment>().HasQueryFilter(x => !x.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceOrderPayment>().HasQueryFilter(x => !x.ServiceOrder.IsDeleted);
        modelBuilder.Entity<ServiceOrderPaymentAttachment>().HasQueryFilter(x => !x.ServiceOrderPayment.ServiceOrder.IsDeleted);

        modelBuilder.Entity<PurchaseRequest>().Property(x => x.IsDeleted).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseRequest>().Property(x => x.Status).IsConcurrencyToken();
        modelBuilder.Entity<Quotation>().Property(x => x.IsDeleted).IsConcurrencyToken();
        modelBuilder.Entity<Quotation>().Property(x => x.Status).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrder>().Property(x => x.IsDeleted).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrder>().Property(x => x.Status).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrder>().Property(x => x.PaymentStatus).IsConcurrencyToken();
        modelBuilder.Entity<ServiceOrder>().Property(x => x.IsDeleted).IsConcurrencyToken();
        modelBuilder.Entity<ServiceOrder>().Property(x => x.ExecutionStatus).IsConcurrencyToken();
        modelBuilder.Entity<Work>().Property(x => x.IsDeleted).IsConcurrencyToken();

        modelBuilder.Entity<WorkflowReturn>(builder =>
        {
            builder.Property(x => x.Reason).HasMaxLength(500);
            builder.Property(x => x.SourceType).HasMaxLength(24);
            builder.Property(x => x.TargetType).HasMaxLength(24);
            builder.HasIndex(x => new { x.RecipientId, x.CreatedAt });
        });
    }
}
