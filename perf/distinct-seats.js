import http from 'k6/http';
import { check } from 'k6';
import { Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://localhost:8080';
const VUS = Number(__ENV.VUS || 100);

const status201 = new Counter('http_status_201');
const status409 = new Counter('http_status_409');
const statusOther = new Counter('http_status_other');

export const options = {
  scenarios: {
    distinct_seats: {
      executor: 'per-vu-iterations',
      vus: VUS,
      iterations: 1,
      maxDuration: '30s',
    },
  },
  thresholds: {
    http_status_201: [`count==${VUS}`],
    http_status_409: ['count==0'],
    http_status_other: ['count==0'],
  },
};

export function setup() {
  const futureDate = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000).toISOString();
  const seatCodes = Array.from({ length: VUS }, (_, i) => `S${String(i + 1).padStart(3, '0')}`);

  const payload = JSON.stringify({
    name: `k6-assentos-distintos-${Date.now()}`,
    date: futureDate,
    seatCodes,
  });

  const res = http.post(`${BASE_URL}/api/events`, payload, {
    headers: { 'Content-Type': 'application/json' },
  });

  check(res, {
    'setup: evento criado (201)': (r) => r.status === 201,
  });

  const body = res.json();
  return {
    eventId: body.id,
    seatIds: body.seats.map((s) => s.id),
  };
}

export default function (data) {
  const seatId = data.seatIds[__VU - 1];
  const payload = JSON.stringify({
    eventId: data.eventId,
    seatId,
    customerEmail: `vu-${__VU}@exemplo.com`,
  });

  const res = http.post(`${BASE_URL}/api/reservations`, payload, {
    headers: { 'Content-Type': 'application/json' },
  });

  if (res.status === 201) {
    status201.add(1);
  } else if (res.status === 409) {
    status409.add(1);
  } else {
    statusOther.add(1);
  }

  check(res, {
    'status esperado (201)': (r) => r.status === 201,
  });
}

export function handleSummary(data) {
  const duration = data.metrics.http_req_duration?.values || {};
  const c201 = data.metrics.http_status_201?.values?.count || 0;
  const c409 = data.metrics.http_status_409?.values?.count || 0;
  const cOther = data.metrics.http_status_other?.values?.count || 0;

  const summary = [
    '=== k6: Reservas em Assentos Distintos ===',
    `Configuração : ${VUS} VUs simultâneos x 1 iteração (${VUS} assentos distintos)`,
    `Latência p95 : ${(duration['p(95)'] || 0).toFixed(2)} ms`,
    `Latência avg : ${(duration.avg || 0).toFixed(2)} ms`,
    `HTTP 201     : ${c201}`,
    `HTTP 409     : ${c409}`,
    `Outros HTTP  : ${cOther}`,
    '',
  ].join('\n');

  return {
    stdout: summary,
  };
}
