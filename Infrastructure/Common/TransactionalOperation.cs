using System;
using System.Threading.Tasks;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Common
{
    /// <summary>
    /// Centralized transactional operation runner.
    /// Eliminates duplicated try/catch/transaction/rollback/logging boilerplate
    /// across write repositories (RentalWriteOperations, RentalRequestWriteOperations, etc.).
    /// </summary>
    public static class TransactionalOperation
    {
        /// <summary>
        /// Executes an action within a database transaction with standardized error handling.
        /// </summary>
        /// <typeparam name="T">Result type.</typeparam>
        /// <param name="context">EF Core DbContext.</param>
        /// <param name="logger">Logger for the calling operation.</param>
        /// <param name="action">Async action that receives the transaction (or null if non-relational).</param>
        /// <param name="operationName">Name used in log messages.</param>
        /// <param name="concurrencyErrorCode">Error code to return on concurrency conflicts.</param>
        /// <param name="uniqueViolationErrorCode">Error code to return on unique-constraint violations.</param>
        /// <returns>Result with success/failure and error details.</returns>
        public static async Task<Result<T>> RunAsync<T>(
            FreeBookDbContext context,
            ILogger logger,
            Func<IDbContextTransaction?, Task<Result<T>>> action,
            string operationName,
            string concurrencyErrorCode = ErrorCodes.Concurrency,
            string uniqueViolationErrorCode = ErrorCodes.UniqueViolation)
        {
            IDbContextTransaction? transaction = null;
            try
            {
                if (context.Database.IsRelational())
                    transaction = await context.Database.BeginTransactionAsync();

                var result = await action(transaction);

                if (transaction is not null)
                    await transaction.CommitAsync();

                return result;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await RollbackAsync(transaction);
                logger.LogWarning(ex, "Concurrency conflict in {Operation}", operationName);
                return Result.Failure<T>(concurrencyErrorCode, "Record was modified by another request");
            }
            catch (Exception ex) when (RentalWriteErrors.IsUniqueViolation(ex))
            {
                await RollbackAsync(transaction);
                logger.LogWarning(ex, "Unique constraint violation in {Operation}", operationName);
                return Result.Failure<T>(uniqueViolationErrorCode, "Duplicate record");
            }
            catch (Exception ex)
            {
                await RollbackAsync(transaction);
                logger.LogError(ex, "Error in {Operation}", operationName);
                return Result.Failure<T>(ErrorCodes.SaveError, ex.Message);
            }
            finally
            {
                if (transaction is not null)
                    await transaction.DisposeAsync();
            }
        }

        /// <summary>
        /// Executes a void action within a database transaction.
        /// </summary>
        public static async Task<Result<bool>> RunAsync(
            FreeBookDbContext context,
            ILogger logger,
            Func<IDbContextTransaction?, Task> action,
            string operationName,
            string concurrencyErrorCode = ErrorCodes.Concurrency,
            string uniqueViolationErrorCode = ErrorCodes.UniqueViolation)
        {
            return await RunAsync<bool>(context, logger, async tx =>
            {
                await action(tx);
                return Result.Success(true);
            }, operationName, concurrencyErrorCode, uniqueViolationErrorCode);
        }

        private static async Task RollbackAsync(IDbContextTransaction? transaction)
        {
            if (transaction is null)
                return;

            try
            {
                await transaction.RollbackAsync();
            }
            catch
            {
                // Original persistence error is the useful one for callers.
            }
        }
    }
}
