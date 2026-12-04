using Application.Common.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;

namespace Api.Extensions;

public static class ExceptionHandlingExtensions
{
    public static void UseExceptionHandling(this WebApplication app)
    {
        app.UseExceptionHandler(new ExceptionHandlerOptions
        {
            // Expected business outcomes become 4xx responses; only unexpected failures are logged as errors.
            SuppressDiagnosticsCallback = context => IsExpected(context.Exception),
            ExceptionHandler = async context =>
            {
                var exception = context.Features
                    .Get<IExceptionHandlerFeature>()
                    ?.Error;

                switch (exception)
                {
                    case ValidationException validationException:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status400BadRequest;

                            context.Response.ContentType = "application/json";

                            var errors = validationException.Errors
                                .GroupBy(x => x.PropertyName)
                                .ToDictionary(
                                    x => x.Key,
                                    x => x.Select(e => e.ErrorMessage).ToArray());

                            // "error" is a single readable message for clients; "errors" keeps the per-field details.
                            var error = validationException.Errors
                                .Select(x => x.ErrorMessage)
                                .FirstOrDefault()
                                ?? validationException.Message;

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error,
                                errors
                            });

                            break;
                        }

                    case ConflictException conflictException:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status409Conflict;

                            context.Response.ContentType = "application/json";

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error = conflictException.Message
                            });

                            break;
                        }

                    case UnauthorizedAccessException:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status401Unauthorized;

                            context.Response.ContentType = "application/json";

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error = "Unauthorized."
                            });

                            break;
                        }

                    case KeyNotFoundException:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status404NotFound;

                            context.Response.ContentType = "application/json";

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error = "Resource was not found."
                            });

                            break;
                        }

                    case ForbiddenAccessException forbiddenException:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status403Forbidden;

                            context.Response.ContentType = "application/json";

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error = forbiddenException.Message
                            });

                            break;
                        }

                    default:
                        {
                            context.Response.StatusCode =
                                StatusCodes.Status500InternalServerError;

                            context.Response.ContentType = "application/json";

                            await context.Response.WriteAsJsonAsync(new
                            {
                                error = "An unexpected error occurred."
                            });

                            break;
                        }
                }
            }
        });
    }

    private static bool IsExpected(Exception exception) =>
        exception is ValidationException
            or ConflictException
            or UnauthorizedAccessException
            or KeyNotFoundException
            or ForbiddenAccessException;
}