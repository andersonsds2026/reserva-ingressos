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
    same_seat_contention: {
      executor: 'per-vu-iterations',
      vus: VUS,
      iterations: 1,
      maxDuration: '30s',
    },
  },
  thresholds: {
    http_status_201: ['count==1'],
    http_status_409: [`count==${VUS - 1}`],
    http_status_other: ['count==0'],
  },
};

export function setup() {
  const futureDate = new Date(Date.now() + 7 * 24 * 60 * 60 * 1000).toISOString();
  const payload = JSON.stringify({
    name: `k6-disputa-mesmo-assento-${Date.now()}`,
    date: futureDate,
    seatCodes: ['A1'],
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
    seatId: body.seats[0].id,
  };
}

export default function (data) {
  const payload = JSON.stringify({
    eventId: data.eventId,
    seatId: data.seatId,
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
    'status esperado (201 ou 409)': (r) => r.status === 201 || r.status === 409,
  });
}

export function handleSummary(data) {
  const duration = data.metrics.http_req_duration?.values || {};
  const c201 = data.metrics.http_status_201?.values?.count || 0;
  const c409 = data.metrics.http_status_409?.values?.count || 0;
  const cOther = data.metrics.http_status_other?.values?.count || 0;

  const summary = [
    '=== k6: Disputa pelo Mesmo Assento ===',
    `Configuração : ${VUS} VUs simultâneos x 1 iteração (1 assento disputado)`,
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
