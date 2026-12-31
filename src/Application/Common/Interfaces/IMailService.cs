// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

namespace CleanArchitecture.Blazor.Application.Common.Interfaces;

public interface IMailService
{
    Task SendAsync(string to, string subject, string body);
    Task SendAsync(string to, string subject, string template, object model);

    /// <summary>
    ///     The HTML body of exactly this template, without sending it. <see cref="SendAsync(string,string,string,object)" />
    ///     uses the template in the current UI language ("_welcome_ar") when there is one.
    /// </summary>
    Task<string> RenderAsync(string template, object model);
}
