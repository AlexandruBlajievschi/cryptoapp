import { useState } from 'react'
import { Accordion, Stack, Text, TextInput } from '@mantine/core'
import { IconSearch } from '@tabler/icons-react'
import { useQuery } from '@tanstack/react-query'
import { getGlossary } from '../../api/getGlossary'
import { QueryStatus } from './-QueryStatus'

export function Glossary() {
  const [search, setSearch] = useState('')
  const glossary = useQuery({
    queryKey: ['learning', 'glossary'],
    queryFn: ({ signal }) => getGlossary(signal),
    staleTime: 60_000,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
    retry: false,
  })
  const filter = search.trim().toLowerCase()
  const terms = glossary.data?.filter((item) =>
    item.term.toLowerCase().includes(filter),
  )
  return (
    <Stack gap="md">
      <QueryStatus query={glossary} label="glossary" />
      {glossary.data?.length === 0 && (
        <Text role="status">No glossary terms are available yet.</Text>
      )}
      {!!glossary.data?.length && (
        <>
          <TextInput
            label="Search glossary"
            type="search"
            placeholder="Try blockchain or wallet"
            leftSection={<IconSearch size={18} aria-hidden />}
            value={search}
            onChange={(event) => setSearch(event.currentTarget.value)}
          />
          <Text role="status" size="sm" c="dimmed">
            {terms?.length
              ? `${terms.length} of ${glossary.data.length} terms`
              : 'No matching terms. Try another word or clear your search.'}
          </Text>
          <Accordion variant="separated" radius="md">
            {terms?.map((item) => (
              <Accordion.Item key={item.id} value={item.term}>
                <Accordion.Control>{item.term}</Accordion.Control>
                <Accordion.Panel>{item.definition}</Accordion.Panel>
              </Accordion.Item>
            ))}
          </Accordion>
        </>
      )}
    </Stack>
  )
}
