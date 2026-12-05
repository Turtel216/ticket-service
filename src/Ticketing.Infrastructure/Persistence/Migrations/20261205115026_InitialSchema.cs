using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Ticketing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    venue = table.Column<string>(type: "text", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_events", x => x.id);
                    table.CheckConstraint("ck_events_starts_after_creation", "starts_at > created_at");
                    table.CheckConstraint("ck_events_status", "status IN ('Draft', 'OnSale', 'Closed')");
                });

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    email = table.Column<string>(type: "text", nullable: false),
                    password_hash = table.Column<string>(type: "text", nullable: false),
                    role = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                    table.CheckConstraint("ck_users_role", "role IN ('Customer', 'Admin')");
                });

            migrationBuilder.CreateTable(
                name: "holds",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    payment_deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_holds", x => x.id);
                    table.CheckConstraint("ck_holds_expires_after_creation", "expires_at > created_at");
                    table.CheckConstraint("ck_holds_payment_deadline", "(status = 'Confirming' AND payment_deadline IS NOT NULL) OR (status IN ('Active', 'Released') AND payment_deadline IS NULL) OR status IN ('Confirmed', 'Expired')");
                    table.CheckConstraint("ck_holds_payment_deadline_after_expiry", "payment_deadline IS NULL OR payment_deadline >= expires_at");
                    table.CheckConstraint("ck_holds_status", "status IN ('Active', 'Confirming', 'Confirmed', 'Released', 'Expired')");
                    table.ForeignKey(
                        name: "fk_holds_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_holds_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    hold_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    total_minor = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bookings", x => x.id);
                    table.CheckConstraint("ck_bookings_confirmed_at", "(status = 'Confirmed') = (confirmed_at IS NOT NULL)");
                    table.CheckConstraint("ck_bookings_currency_iso", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_bookings_status", "status IN ('PendingPayment', 'Confirmed', 'Cancelled')");
                    table.CheckConstraint("ck_bookings_total_minor_not_negative", "total_minor >= 0");
                    table.ForeignKey(
                        name: "fk_bookings_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookings_holds_hold_id",
                        column: x => x.hold_id,
                        principalTable: "holds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bookings_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider_key = table.Column<string>(type: "text", nullable: false),
                    provider_payment_id = table.Column<string>(type: "text", nullable: true),
                    status = table.Column<string>(type: "text", nullable: false),
                    failure_code = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    amount_minor = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => x.id);
                    table.CheckConstraint("ck_payments_amount_minor_not_negative", "amount_minor >= 0");
                    table.CheckConstraint("ck_payments_currency_iso", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_payments_failure_code", "(status = 'Declined') = (failure_code IS NOT NULL)");
                    table.CheckConstraint("ck_payments_provider_payment_id", "(status IN ('Succeeded', 'Refunded')) = (provider_payment_id IS NOT NULL)");
                    table.CheckConstraint("ck_payments_status", "status IN ('Pending', 'Succeeded', 'Declined', 'Unknown', 'Refunded')");
                    table.ForeignKey(
                        name: "fk_payments_bookings_booking_id",
                        column: x => x.booking_id,
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "seats",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    hold_id = table.Column<Guid>(type: "uuid", nullable: true),
                    held_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    row = table.Column<string>(type: "text", nullable: false),
                    section = table.Column<string>(type: "text", nullable: false),
                    price_minor = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_seats", x => x.id);
                    table.CheckConstraint("ck_seats_currency_iso", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_seats_held", "(status = 'Held') = (hold_id IS NOT NULL) AND (status = 'Held') = (held_until IS NOT NULL)");
                    table.CheckConstraint("ck_seats_number_positive", "number >= 1");
                    table.CheckConstraint("ck_seats_price_minor_not_negative", "price_minor >= 0");
                    table.CheckConstraint("ck_seats_sold", "(status = 'Sold') = (booking_id IS NOT NULL)");
                    table.CheckConstraint("ck_seats_status", "status IN ('Available', 'Held', 'Sold')");
                    table.ForeignKey(
                        name: "fk_seats_bookings_booking_id",
                        column: x => x.booking_id,
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_seats_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_seats_holds_hold_id",
                        column: x => x.hold_id,
                        principalTable: "holds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "hold_items",
                columns: table => new
                {
                    seat_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hold_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_minor = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hold_items", x => new { x.hold_id, x.seat_id });
                    table.CheckConstraint("ck_hold_items_currency_iso", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_hold_items_price_minor_not_negative", "price_minor >= 0");
                    table.ForeignKey(
                        name: "fk_hold_items_holds_hold_id",
                        column: x => x.hold_id,
                        principalTable: "holds",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_hold_items_seats_seat_id",
                        column: x => x.seat_id,
                        principalTable: "seats",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_event_id",
                table: "bookings",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_user_id_created_at",
                table: "bookings",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ux_bookings_hold_id",
                table: "bookings",
                column: "hold_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_hold_items_seat_id",
                table: "hold_items",
                column: "seat_id");

            migrationBuilder.CreateIndex(
                name: "ix_holds_event_id",
                table: "holds",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_holds_expires_at_active",
                table: "holds",
                column: "expires_at",
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "ix_holds_payment_deadline_confirming",
                table: "holds",
                column: "payment_deadline",
                filter: "status = 'Confirming'");

            migrationBuilder.CreateIndex(
                name: "ux_holds_user_event_open",
                table: "holds",
                columns: new[] { "user_id", "event_id" },
                unique: true,
                filter: "status IN ('Active', 'Confirming')");

            migrationBuilder.CreateIndex(
                name: "ix_payments_booking_id",
                table: "payments",
                column: "booking_id");

            migrationBuilder.CreateIndex(
                name: "ux_payments_booking_open",
                table: "payments",
                column: "booking_id",
                unique: true,
                filter: "status IN ('Pending', 'Unknown')");

            migrationBuilder.CreateIndex(
                name: "ux_payments_provider_key",
                table: "payments",
                column: "provider_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_seats_booking_id",
                table: "seats",
                column: "booking_id");

            migrationBuilder.CreateIndex(
                name: "ix_seats_event_id_status",
                table: "seats",
                columns: new[] { "event_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_seats_held_until_held",
                table: "seats",
                column: "held_until",
                filter: "status = 'Held'");

            migrationBuilder.CreateIndex(
                name: "ix_seats_hold_id",
                table: "seats",
                column: "hold_id");

            migrationBuilder.CreateIndex(
                name: "ux_users_email",
                table: "users",
                column: "email",
                unique: true);

            // Hand-written: EF Core 10 cannot declare an index over complex-type properties
            // (SeatLabel), so the model does not know this index. Keep it in any squashed or
            // regenerated migration; SchemaTests checks that it exists.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_seats_event_label ON seats (event_id, section, row, number);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hold_items");

            migrationBuilder.DropTable(
                name: "payments");

            migrationBuilder.DropTable(
                name: "seats");

            migrationBuilder.DropTable(
                name: "bookings");

            migrationBuilder.DropTable(
                name: "holds");

            migrationBuilder.DropTable(
                name: "events");

            migrationBuilder.DropTable(
                name: "users");
        }
    }
}
