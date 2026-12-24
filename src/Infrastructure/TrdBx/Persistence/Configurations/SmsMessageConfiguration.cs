using CleanArchitecture.Blazor.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CleanArchitecture.Blazor.Infrastructure.Persistence.Configurations;

public class SmsMessageConfiguration : IEntityTypeConfiguration<SmsMessage>
{
    public void Configure(EntityTypeBuilder<SmsMessage> builder)
    {
        builder.ToTable("SmsMessages");

        builder.Ignore(e => e.DomainEvents);

        builder.HasKey(x => x.Id);

        builder.Property(x => x.To)
            .IsRequired()
            .HasMaxLength(20)
            .HasColumnName("To");
        
        builder.Property(x => x.From)
            .HasMaxLength(32) // same as SmsInboundParts.From; alphanumeric sender names can exceed 20
            .HasColumnName("From");

        builder.Property(x => x.Body)
            .IsRequired()
            .HasMaxLength(4000) // InboundSmsAssembler.MaxBodyLength: 25 concatenated parts
            .HasColumnName("Body");
        
        builder.Property(x => x.SimSlot)
            .HasConversion<int>()
            .IsRequired()
            .HasColumnName("SimSlot");

        builder.Property(x => x.Reference)
            .HasMaxLength(512)
            .HasColumnName("Reference");

        builder.Property(x => x.GatewayId)
            .HasMaxLength(512)
            .HasColumnName("GatewayId");

        builder.Property(x => x.Direction)
            .HasConversion<int>()
            .IsRequired()
            .HasColumnName("Direction");

        builder.Property(x => x.Status)
            .HasConversion<int>()
            .IsRequired()
            .HasColumnName("Status");

        builder.Property(x => x.Error)
            .HasMaxLength(1024)
            .HasColumnName("Error");

        builder.Property(e => e.SentAt)
            .HasColumnName("SentAt");

        builder.Property(e => e.DeliveredAt)
            .HasColumnName("DeliveredAt");

        builder.Property(e => e.ReceivedAt)
            .HasColumnName("ReceivedAt");

        builder.Property(x => x.AssemblyKey)
                    .HasColumnName("AssemblyKey")
                    .HasMaxLength(200);
        builder.Property(x => x.PartsGatewayIds)
                .HasColumnName("PartsGatewayIds")
                .HasMaxLength(2000);


        // Inbound dedupe: the gateway's id plus the phone's timestamp, because the gateway
        // restarts its ids after a reinstall. Outbound rows have no ReceivedAt and are not covered.
        builder.HasIndex(x => new { x.Direction, x.GatewayId, x.ReceivedAt })
            .IsUnique()
            .HasFilter("\"GatewayId\" IS NOT NULL AND \"ReceivedAt\" IS NOT NULL")
            .HasDatabaseName("UX_SmsMessage_InboundGatewayId");

        // Multipart assembly claim: one SmsMessage per set of parts (see InboundSmsAssembler).
        builder.HasIndex(x => x.AssemblyKey)
         .IsUnique()
         .HasFilter("\"AssemblyKey\" IS NOT NULL")
         .HasDatabaseName("UX_SmsMessage_AssemblyKey");

        builder.Property(x => x.RetryOfId)
            .HasColumnName("RetryOfId");

        // A message can be retried once; the second of two simultaneous resends fails here.
        builder.HasIndex(x => x.RetryOfId)
            .IsUnique()
            .HasFilter("\"RetryOfId\" IS NOT NULL")
            .HasDatabaseName("UX_SmsMessage_RetryOfId");

        builder.HasIndex(x => x.CreatedAt);

        // Send and delivery results from the gateway find their message by reference.
        builder.HasIndex(x => x.Reference)
            .HasFilter("\"Reference\" IS NOT NULL")
            .HasDatabaseName("IX_SmsMessage_Reference");


    }
}