import { isStepAnswered, toRequest, type Answers } from './questionnaire'

const full: Answers = {
  company: 'Couple',
  interests: ['Culture', 'Nature'],
  atmosphere: 'Romantic',
  budgetPerPerson: null,
  durationHours: 4,
  startMode: 'district',
  districtCode: 'podilskyi',
}

describe('questionnaire', () => {
  it('«без обмежень» — це відповідь, а не пропуск', () => {
    expect(isStepAnswered(3, { budgetPerPerson: null })).toBe(true)
    expect(isStepAnswered(3, {})).toBe(false)
  })

  it('будує запит із районом і подією «неважливо» за замовчуванням', () => {
    expect(toRequest(full)).toEqual({
      company: 'Couple',
      interests: ['Culture', 'Nature'],
      atmosphere: 'Romantic',
      budgetPerPerson: null,
      durationHours: 4,
      wantEvent: 'Any',
      startAt: null,
      start: { districtCode: 'podilskyi', lat: null, lng: null },
    })
  })

  it('приймає від 1 до 3 інтересів', () => {
    expect(isStepAnswered(1, { interests: [] })).toBe(false)
    expect(toRequest({ ...full, interests: [] })).toBeNull()
    expect(toRequest({ ...full, interests: ['Culture', 'Nature', 'History', 'Food'] })).toBeNull()
  })

  it('без точки старту запит не будується', () => {
    expect(toRequest({ ...full, startMode: 'map', districtCode: null })).toBeNull()
    expect(toRequest({ ...full, startMode: 'map', point: { lat: 50.45, lng: 30.52 } })?.start).toEqual({
      lat: 50.45,
      lng: 30.52,
      districtCode: null,
    })
  })
})
