using System;
using Domin.Entity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Common
{
    /// <summary>
    /// Maps persistence failures from rental transactions to stable error codes.
    /// Controllers translate these codes to localized messages.
    /// </summary>
    internal static class RentalWriteErrors
    {
        internal static Error Concurrency(Exception ex, string staleCode, string conflictCode)
        {
            if (ex is DbUpdateConcurrencyException concurrency &&
                ContainsEntity(concurrency, typeof(BookCopy), typeof(RentalCopy)))
            {
                return new Error(conflictCode, "A selected copy changed while the operation was in progress", ex.Message);
            }

            return new Error(staleCode, "The record changed while the operation was in progress", ex.Message);
        }

        internal static Error UniqueConflict(Exception ex, string code)
            => new(code, "Another operation created the same record first", ex.Message);

        internal static Error Fallback(Exception ex, string code, string message)
            => new(code, message, ex.Message);

        internal static bool IsUniqueViolation(Exception ex)
        {
            for (Exception? current = ex; current is not null; current = current.InnerException)
            {
                if (current is SqlException sql && (sql.Number == 2601 || sql.Number == 2627))
                    return true;
            }

            return false;
        }

        internal static bool IsForeignKeyViolation(Exception ex)
        {
            for (Exception? current = ex; current is not null; current = current.InnerException)
            {
                if (current is SqlException sql && sql.Number == 547)
                    return true;
            }

            return false;
        }

        private static bool ContainsEntity(DbUpdateConcurrencyException exception, params Type[] entityTypes)
        {
            foreach (var entry in exception.Entries)
            {
                foreach (var entityType in entityTypes)
                {
                    if (entityType.IsInstanceOfType(entry.Entity))
                        return true;
                }
            }

            return false;
        }
    }
}
