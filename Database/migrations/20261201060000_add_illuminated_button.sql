-- Definitions only: this migration does not register any operational buttons.
CREATE TABLE "public"."illuminated_button" (
    "name" text NOT NULL,
    "station_id" text NOT NULL,
    "kind" integer NOT NULL,
    "is_pressed" boolean NOT NULL DEFAULT false,
    "is_lit" boolean NULL,
    "upper_is_lit" boolean NULL,
    "lower_is_lit" boolean NULL,
    PRIMARY KEY ("name"),
    CONSTRAINT "illuminated_button_station_id_fkey" FOREIGN KEY ("station_id") REFERENCES "public"."station" ("id"),
    CONSTRAINT "illuminated_button_lamps_check" CHECK (
        (kind = 0 AND is_lit IS NOT NULL AND upper_is_lit IS NULL AND lower_is_lit IS NULL)
        OR (kind = 1 AND is_lit IS NULL AND upper_is_lit IS NOT NULL AND lower_is_lit IS NOT NULL)
    )
);
CREATE INDEX "illuminated_button_station_id_idx" ON "public"."illuminated_button" ("station_id");
