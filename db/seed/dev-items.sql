-- Development seed data: 32 sample items. NOT a migration — never runs automatically.
-- Idempotent: re-running inserts nothing new (fixed UUIDv7 ids + ON CONFLICT DO NOTHING).
--
--   /Applications/Postgres.app/Contents/Versions/latest/bin/psql -d bellhop -f db/seed/dev-items.sql
--   docker compose exec -T postgres psql -U bellhop -d bellhop < db/seed/dev-items.sql

INSERT INTO items (id, name, description, created_at_utc) VALUES
    ('01a1961f-5c00-73b5-a1c4-08f478698af9', 'Luggage cart', 'Brass frame, four swivel wheels, holds up to six suitcases.', '2026-11-01T08:00:00Z'),
    ('01a199cb-9b20-7232-b077-f48d40e62a00', 'Garment rack', 'Rolling rack for suits and dresses awaiting pickup.', '2026-11-02T01:07:00Z'),
    ('01a19d77-da40-7bc5-a7f4-0c0635890583', 'Bell desk bell', 'Polished nickel call bell for the front desk.', '2026-11-02T18:14:00Z'),
    ('01a1a124-1960-7171-a10f-da3126fbc652', 'Valet key cabinet', 'Lockable wall cabinet with 120 numbered hooks.', '2026-11-03T11:21:00Z'),
    ('01a1a4d0-5880-7692-aa45-8d566de318e3', 'Umbrella stand', 'Lobby stand with 24 loaner umbrellas.', '2026-11-04T04:28:00Z'),
    ('01a1a87c-97a0-7d0a-9e7a-ac4889501981', 'Luggage tag set', 'Pack of 500 numbered claim tags with tear-off stubs.', '2026-11-04T21:35:00Z'),
    ('01a1ac28-d6c0-779b-993b-558a74623b9d', 'Wheelchair', 'Standard folding wheelchair available to guests on request.', '2026-11-05T14:42:00Z'),
    ('01a1afd5-15e0-784f-808a-36c843a32289', 'Baby cot', 'Foldable travel cot with fitted sheet.', '2026-11-06T07:49:00Z'),
    ('01a1b381-5500-719c-a333-5b813be5a047', 'Ironing board', 'Full-size board with steam iron, delivered to rooms.', '2026-11-07T00:56:00Z'),
    ('01a1b72d-9420-76df-9346-4614f5852ec8', 'Extra pillows', 'Hypoallergenic pillows, pair.', '2026-11-07T18:03:00Z'),
    ('01a1bad9-d340-7fc0-ac80-b514692e99e4', 'Rollaway bed', 'Single rollaway bed with linens.', '2026-11-08T11:10:00Z'),
    ('01a1be86-1260-73ac-ab0f-ef3c4e8d1c11', 'Phone charger kit', 'USB-C, Lightning and micro-USB cables with wall adapter.', '2026-11-09T04:17:00Z'),
    ('01a1c232-5180-740f-bccd-ab6814e45b8a', 'Travel adapter', 'Universal plug adapter for international guests.', '2026-11-09T21:24:00Z'),
    ('01a1c5de-90a0-738f-9af7-6f1d51acbb7a', 'Shoe shine kit', 'Brushes, cloths and neutral, black and brown polish.', '2026-11-10T14:31:00Z'),
    ('01a1c98a-cfc0-7e62-895d-cd10972e6ba2', 'Luggage scale', 'Digital hanging scale, up to 50 kg.', '2026-11-11T07:38:00Z'),
    ('01a1cd37-0ee0-75a8-b0e7-0cdd96a7506d', 'Ski storage rack', 'Locker rack for skis and snowboards.', '2026-11-12T00:45:00Z'),
    ('01a1d0e3-4e00-774c-9e4f-c04debba8c90', 'Bicycle loaner', 'City bike with helmet and lock.', '2026-11-12T17:52:00Z'),
    ('01a1d48f-8d20-741f-a4b3-ce988bc55163', 'Car seat', 'Forward-facing child car seat for airport transfers.', '2026-11-13T10:59:00Z'),
    ('01a1d83b-cc40-760f-9072-ae7407b188ca', 'Pet bed', 'Medium dog bed with water bowl.', '2026-11-14T04:06:00Z'),
    ('01a1dbe8-0b60-74be-8b37-f43ed0012a16', 'Humidifier', 'Ultrasonic room humidifier.', '2026-11-14T21:13:00Z'),
    ('01a1df94-4a80-7887-b88e-a0bab2b21942', 'Desk lamp', 'Adjustable LED lamp for in-room work.', '2026-11-15T14:20:00Z'),
    ('01a1e340-89a0-7471-98f2-cafb7cca5823', 'Yoga mat', 'Non-slip mat with strap.', '2026-11-16T07:27:00Z'),
    ('01a1e6ec-c8c0-7f9f-9fd3-407952eb7a49', 'Beach towel set', 'Two oversized pool and beach towels.', '2026-11-17T00:34:00Z'),
    ('01a1ea99-07e0-7016-9ddc-54f830ff1124', 'Picnic basket', 'Wicker basket with plates, cutlery and blanket.', '2026-11-17T17:41:00Z'),
    ('01a1ee45-4700-7062-b977-b3e9d71d2e9b', 'Board game box', 'Chess, cards and three family board games.', '2026-11-18T10:48:00Z'),
    ('01a1f1f1-8620-7684-93ea-a3e99d092ea2', 'Garment bag', 'Breathable suit bag for checked-out guests'' clothing.', '2026-11-19T03:55:00Z'),
    ('01a1f59d-c540-7d27-b907-445973cba879', 'Coat check tickets', 'Roll of 1,000 paired coat check tickets.', '2026-11-19T21:02:00Z'),
    ('01a1f94a-0460-705c-ba66-350bce7b9fad', 'Lost and found bin', 'Labeled bin for items found in public areas.', '2026-11-20T14:09:00Z'),
    ('01a1fcf6-4380-7e09-9f79-de3f0a18d171', 'Package trolley', 'Flatbed trolley for deliveries and parcels.', '2026-11-21T07:16:00Z'),
    ('01a200a2-82a0-76e7-9b23-1aae612e63dd', 'Welcome amenity tray', 'Fruit, water and a handwritten note.', '2026-11-22T00:23:00Z'),
    ('01a2044e-c1c0-7887-b89a-9787bcf4f647', 'Rain poncho', 'Single-use poncho for outdoor events.', '2026-11-22T17:30:00Z'),
    ('01a207fb-00e0-7de2-8457-32a56f416a11', 'First aid kit', NULL, '2026-11-23T10:37:00Z')
ON CONFLICT (id) DO NOTHING;
