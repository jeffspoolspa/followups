-- Run at every start, so it only ever adds.
create table if not exists offers (
  id uuid primary key,
  token text not null unique,
  customer_ref text not null,
  customer_name text not null,
  address text not null,
  visit_date date not null,
  technician text not null,
  name_on_page text not null,
  items jsonb not null check (jsonb_typeof(items) = 'array' and items <> '[]'),   -- [{kind, issue: {findings, details}, priceCents, approved}]
  made_by text not null,
  created_at timestamptz not null,
  expires_at timestamptz not null,
  opened_at timestamptz,
  withdrawn_at timestamptz,
  approved_at timestamptz,
  order_status text not null check (order_status in ('none', 'waiting', 'made', 'office')),
  work_order text,
  problem text,
  office_to_tell boolean not null,
  office_told_at timestamptz,
  constraint approved_has_an_order check ((approved_at is null) = (order_status = 'none')),
  constraint approved_has_an_item check ((approved_at is not null) = (items @> '[{"approved": true}]')),
  constraint approved_is_not_withdrawn check (approved_at is null or withdrawn_at is null),
  constraint made_has_its_number check (order_status <> 'made' or work_order is not null)
);
create index if not exists offers_customer on offers (customer_ref);
create index if not exists offers_to_follow on offers (approved_at) where order_status = 'waiting' or office_to_tell;

-- Every request to ionservice, saved exactly as it is sent, before it is sent, with what came back.
create table if not exists ion_requests (
  id uuid primary key,                                  -- the Idempotency-Key it is sent under
  offer_id uuid not null unique references offers (id), -- one work order per offer
  method text not null,
  path text not null,
  body json not null,                                   -- json, not jsonb: kept to the character, so a resend is the same
  saved_at timestamptz not null,
  sends int not null default 0,
  last_sent_at timestamptz,
  answered_at timestamptz,
  status int,                                           -- ionservice's HTTP status; null when it could not be reached
  answer jsonb,                                         -- its answer, whole
  error text,                                           -- why there was no answer
  outcome text not null default 'saved' check (outcome in ('saved', 'waiting', 'made', 'office'))
);
-- Nothing reaches these tables but the app's own connection (Supabase serves tables without row security to anyone).
alter table offers enable row level security;
alter table ion_requests enable row level security;
