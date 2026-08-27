using GloryCafe.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace GloryCafe.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Product> Products { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<AdminUser> AdminUsers { get; }
    DbSet<ShopSettings> ShopSettings { get; }

    DatabaseFacade Database { get; }

    /// <summary>
    /// Needed to set the ORIGINAL value of a concurrency token: the value
    /// the client last read, which is what the UPDATE's WHERE clause has
    /// to match. Assigning the property normally sets the *current* value,
    /// which EF would happily write and never compare. (GC-007 · C2)
    ///
    /// Consistent with the rest of this interface, which already hands out
    /// <see cref="DbSet{TEntity}"/> and <see cref="DatabaseFacade"/>.
    /// </summary>
    EntityEntry<TEntity> Entry<TEntity>(TEntity entity) where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
