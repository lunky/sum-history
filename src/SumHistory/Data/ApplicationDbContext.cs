using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SumHistory.Contracts;

namespace SumHistory.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options), IDataProtectionKeyContext
{
    public DbSet<SumResult> SumResults => Set<SumResult>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SumResult>(entity =>
        {
            entity.Property(r => r.FileName).HasMaxLength(UploadLimits.MaxFileNameLength);
            entity.Property(r => r.Column).HasMaxLength(3);
            entity.Property(r => r.Note).HasMaxLength(UploadLimits.MaxNoteLength);
            entity.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(r => new { r.UserId, r.CreatedAt });
        });
    }
}
