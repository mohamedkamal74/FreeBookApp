using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace FreeBook.TagHelpers
{
    /// <summary>
    /// Marks a navigation link as active when the current request path matches its
    /// generated href. Links carrying a fragment (for example <c>/#availableBooks</c>)
    /// are left to the client-side hash handler because fragments never reach the server.
    /// </summary>
    [HtmlTargetElement("a", Attributes = "bk-nav")]
    public class ActiveNavTagHelper : TagHelper
    {
        public override int Order => 1000;

        [ViewContext]
        [HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = default!;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            output.Attributes.RemoveAll("bk-nav");

            var href = output.Attributes["href"]?.Value?.ToString();
            if (string.IsNullOrWhiteSpace(href) || href.StartsWith("#", StringComparison.Ordinal))
            {
                return;
            }

            if (!IsActive(href, ViewContext.HttpContext.Request.Path.Value))
            {
                return;
            }

            TagHelperClassHelper.AddClass(output, "active");
            output.Attributes.SetAttribute("aria-current", "page");
        }

        private static bool IsActive(string href, string? currentPath)
        {
            if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
                || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var pathPart = href;
            var hashIndex = pathPart.IndexOf('#');
            if (hashIndex >= 0)
            {
                // A fragment never reaches the server. The client-side hash handler
                // (app.js) highlights section links such as /#availableBooks.
                return false;
            }

            var queryIndex = pathPart.IndexOf('?');
            if (queryIndex >= 0)
            {
                pathPart = pathPart[..queryIndex];
            }

            var linkPath = Normalize(pathPart);
            var requestPath = Normalize(currentPath);

            if (string.Equals(linkPath, requestPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (linkPath == "/")
            {
                return requestPath is "/" or "/home" or "/home/index";
            }

            if (linkPath.EndsWith("/index", StringComparison.OrdinalIgnoreCase))
            {
                var controllerPath = linkPath[..^"/index".Length];
                if (string.Equals(requestPath, controllerPath, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (linkPath == "/admin/dashboard/index"
                    && requestPath is "/admin" or "/admin/dashboard")
                {
                    return true;
                }
            }

            return false;
        }

        private static string Normalize(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return "/";
            }

            var normalized = path.Trim().Split('?', '#')[0];
            if (normalized.Length > 1)
            {
                normalized = normalized.TrimEnd('/');
            }
            return normalized.Length == 0 ? "/" : normalized;
        }
    }

    /// <summary>
    /// Adds <c>menu-open</c> to an AdminLTE treeview <c>&lt;li&gt;</c> and <c>active</c>
    /// to its header link when the current route belongs to one of the listed controllers.
    /// Attribute value is a comma-separated list of controller names.
    /// </summary>
    [HtmlTargetElement("li", Attributes = "bk-nav-group")]
    [HtmlTargetElement("a", Attributes = "bk-nav-group")]
    public class ActiveNavGroupTagHelper : TagHelper
    {
        [ViewContext]
        [HtmlAttributeNotBound]
        public ViewContext ViewContext { get; set; } = default!;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            var controllers = output.Attributes["bk-nav-group"]?.Value?.ToString();
            output.Attributes.RemoveAll("bk-nav-group");

            if (string.IsNullOrWhiteSpace(controllers))
            {
                return;
            }

            var currentController = ViewContext.RouteData.Values["controller"]?.ToString();
            if (string.IsNullOrWhiteSpace(currentController))
            {
                return;
            }

            var names = controllers
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (!names.Any(name => string.Equals(name, currentController, StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }

            if (string.Equals(output.TagName, "li", StringComparison.OrdinalIgnoreCase))
            {
                TagHelperClassHelper.AddClass(output, "menu-open");
            }
            else
            {
                TagHelperClassHelper.AddClass(output, "active");
                output.Attributes.SetAttribute("aria-current", "page");
            }
        }
    }

    internal static class TagHelperClassHelper
    {
        public static void AddClass(TagHelperOutput output, string className)
        {
            var existing = output.Attributes["class"]?.Value?.ToString();
            var classes = new List<string>();
            if (!string.IsNullOrWhiteSpace(existing))
            {
                classes.AddRange(existing.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            }

            if (!classes.Any(item => string.Equals(item, className, StringComparison.OrdinalIgnoreCase)))
            {
                classes.Add(className);
            }

            output.Attributes.SetAttribute("class", string.Join(' ', classes));
        }
    }
}
